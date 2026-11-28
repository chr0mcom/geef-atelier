using System.Net;
using System.Text;
using Geef.Atelier.Application.Pricing;
using Geef.Atelier.Core.Configuration;
using Geef.Atelier.Core.Domain;
using Geef.Atelier.Core.Domain.Crew.Models;
using Geef.Atelier.Core.Domain.Crew.Profiles;
using Geef.Atelier.Core.Domain.Review.Style;
using Geef.Atelier.Core.Domain.Warnings;
using Geef.Atelier.Infrastructure.Llm;
using Microsoft.Extensions.Logging;

namespace Geef.Atelier.Infrastructure.Pipeline.Review.Style;

/// <summary>
/// <see cref="IStyleEditor"/> over OpenRouter and the client without automatic retries, one instance per run. The prompt is the
/// embedded resource <see cref="PromptResourceName"/> (any <c>*.md</c> file of this folder is embedded under this naming).
/// The model is always <see cref="ModelMatrix.StyleEditorModel"/> at <see cref="ModelMatrix.OpenRouter"/>, whatever the profile
/// says, because no other model ever takes its place. One call per piece of the text; the pieces run side by side through the gate
/// of OpenRouter, and each call's time limit starts after the gate. After HTTP 402 or an unusable answer no further piece is sent.
/// Neither the text nor an answer is logged.
/// </summary>
internal sealed class StyleEditor(
    RoleProfile profile,
    ILlmClientResolver resolver,
    IModelCallGate gate,
    IRunBudget budget,
    IStyleLedger ledger,
    StylePassOptions options,
    IPricingCatalog? pricing,
    ICostAccumulator? costs,
    ILogger<StyleEditor> logger) : IStyleEditor
{
    /// <summary>Name of the embedded prompt file.</summary>
    public const string PromptResourceName = "Geef.Atelier.Infrastructure.Pipeline.Review.Style.lektorat.de.md";

    /// <summary>Name under which the prompt version is recorded for the report.</summary>
    public const string PromptName = "lektorat";

    /// <summary>Version of the prompt, recorded in the report; it changes whenever the wording of the prompt file changes.</summary>
    public const string PromptVersion = "lektorat-1";

    private const string ReasoningEffortFallback = "high";

    /// <summary>With less time than this left no further call is started.</summary>
    internal static readonly TimeSpan MinimumCallTime = TimeSpan.FromSeconds(30);

    private static readonly Lazy<string> Prompt = new(ReadPrompt);

    /// <summary>The prompt file as it is embedded.</summary>
    internal static string PromptFile => Prompt.Value;

    /// <summary>The output limit of a call for a piece of <paramref name="chars"/> characters.</summary>
    internal static int MaxTokensFor(int chars, StylePassOptions options) =>
        Math.Clamp(options.MaxTokensBase + chars, options.MaxTokensFloor, options.MaxTokensCeiling);

    /// <inheritdoc/>
    public async Task<StyleAttempt> EditAsync(StyleEditInput input, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(input);
        ct.ThrowIfCancellationRequested();
        budget.StartStylePhase();

        var original = ledger.ChampionText;
        var attempt = new StyleAttempt(input.Iteration, input.Attempt, StyleCallOutcome.ServiceFailed, original, [original], [], null, 0,
            new StyleConstraints(null, 0, [], [], false, false, false, [], false, []), [], null, ModelMatrix.StyleEditorModel, null,
            null, 0);
        var tally = new Tally();
        try
        {
            var (constraints, retry) = StyleConstraintsBuilder.Build(input, ledger, options);
            attempt = attempt with { Constraints = constraints };
            var pieces = StyleSplitter.Pieces(original, options);
            attempt = attempt with { OriginalPieces = pieces };
            var system = StylePassEnvelope.SplitPrompt(PromptFile).System;
            ledger.RecordPromptVersion(PromptName, PromptVersion);

            var sent = pieces.Select((_, i) => StyleConstraintsBuilder.ForPiece(constraints, retry, pieces, i)).ToList();
            var textsorte = ledger.Rubric?.LektoratTextsorte;
            var results = await Task.WhenAll(pieces.Select((piece, i) =>
                EditPieceAsync(input.Iteration, system, piece, textsorte, sent[i], tally, ct)));

            attempt = Combine(attempt, results, sent);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError("Style edit in iteration {Iteration} failed: {Error}", input.Iteration, ex.ToRedactedLogText());
        }

        attempt = attempt with { Calls = tally.Calls, CostUsd = tally.CostUsd, Model = tally.Model ?? attempt.Model };
        ledger.RecordStyleAttempt(attempt);
        return attempt;
    }

    private static StyleAttempt Combine(StyleAttempt attempt, IReadOnlyList<PieceResult> results, IReadOnlyList<StyleConstraints> sent)
    {
        var outcome =
            results.Any(r => r.State == PieceState.NoCredit) ? StyleCallOutcome.NoCredit
            : results.Any(r => r.State == PieceState.Failed) ? StyleCallOutcome.ServiceFailed
            : results.All(r => r.State == PieceState.Skipped) ? StyleCallOutcome.OutOfTime
            : StyleCallOutcome.Answered;

        var used = sent.Where((_, i) => results[i].Sent).ToList();
        var providers = results.Select(r => r.Provider).Where(p => !string.IsNullOrWhiteSpace(p)).Distinct().ToList();
        attempt = attempt with
        {
            Outcome = outcome,
            AuflagenKinds = StyleConstraintsBuilder.Kinds(used),
            Classification = results.Select(r => r.Classification).FirstOrDefault(c => c is not null),
            Provider = providers.Count == 0 ? null : string.Join(", ", providers),
        };
        if (outcome != StyleCallOutcome.Answered)
            return attempt;

        var pieces = attempt.OriginalPieces;
        var edited = pieces.Select((piece, i) =>
            results[i].Text is { } text && !SameWording(text, piece) ? text : piece).ToList();
        return attempt with
        {
            EditedPieces = edited,
            Edited = edited.SequenceEqual(pieces, StringComparer.Ordinal) ? attempt.Original : string.Join(StyleSplitter.PieceSeparator, edited),
            PiecesNotEdited = results.Count(r => r.State == PieceState.Skipped),
        };
    }

    private static bool SameWording(string a, string b) =>
        string.Equals(Normalize(a), Normalize(b), StringComparison.Ordinal);

    private static string Normalize(string text) => text.Replace("\r\n", "\n", StringComparison.Ordinal).Trim();

    private async Task<PieceResult> EditPieceAsync(int iteration, string system, string piece, string? textsorte,
        StyleConstraints constraints, Tally tally, CancellationToken ct)
    {
        await Task.Yield();
        if (tally.Stopped || budget.TimeLeft(ModelSlot.StyleEditor) < MinimumCallTime)
            return PieceResult.Skipped;

        using var slot = await gate.EnterAsync(ModelMatrix.OpenRouter, budget.TimeLeft(ModelSlot.StyleEditor), ct);
        if (slot is null || tally.Stopped)
            return PieceResult.Skipped;

        var left = budget.TimeLeft(ModelSlot.StyleEditor);
        if (left < MinimumCallTime)
            return PieceResult.Skipped;

        var own = StyleSplitter.CallLimit(piece.Length, options);
        var limit = own < left ? own : left;
        var user = StylePassEnvelope.BuildData(piece, textsorte, constraints);
        if (!budget.TryTakeCall(ModelSlot.StyleEditor, system.Length + user.Length))
        {
            logger.LogWarning("Style edit in iteration {Iteration}: the budget of the run allows no further call.", iteration);
            return PieceResult.Skipped;
        }

        var result = await CallAsync(iteration, system, user, piece, limit, tally, ct);
        if (result.State != PieceState.Answered)
            tally.Stop();
        return result;
    }

    private async Task<PieceResult> CallAsync(int iteration, string system, string user, string piece, TimeSpan limit, Tally tally,
        CancellationToken ct)
    {
        using var timeout = new CancellationTokenSource(limit);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, timeout.Token);
        var maxTokens = MaxTokensFor(piece.Length, options);
        try
        {
            var (client, model, _) = resolver.ForProfile(ModelMatrix.OpenRouter, ModelMatrix.StyleEditorModel, maxTokens,
                HttpClientNames.LlmStyle);
            tally.Sending(model);
            var response = await client.CompleteAsync(new LlmRequest
            {
                Model = model,
                SystemPrompt = system,
                UserPrompt = user,
                MaxTokens = maxTokens,
                ReasoningEffort = Effort(options.ReasoningEffort),
                ProviderPreferences = new LlmProviderPreferences(options.EffectiveProviders(), AllowFallbacks: true, Zdr: true,
                    DataCollection: "deny"),
                IncludeUsage = true,
            }, linked.Token);
            RecordCost(response, model, iteration, tally);

            if (!string.IsNullOrWhiteSpace(response.Refusal) || response.FinishReason is "length" or "content_filter" or "error")
                return Unusable(iteration, $"finish_reason={response.FinishReason}, refused={!string.IsNullOrWhiteSpace(response.Refusal)}", response.Provider);

            var answer = StylePassEnvelope.Parse(response.Text, piece);
            if (!answer.Parseable || string.IsNullOrWhiteSpace(answer.Text))
                return Unusable(iteration, "unreadable answer", response.Provider);

            return new PieceResult(PieceState.Answered, StylePassEnvelope.Restore(answer.Text), answer.Classification, response.Provider, true);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            logger.LogWarning("Style edit in iteration {Iteration}: no answer within {Seconds} s.", iteration, (int)limit.TotalSeconds);
            return PieceResult.Failed(null);
        }
        catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.PaymentRequired)
        {
            logger.LogWarning("Style edit in iteration {Iteration}: the service has no credit (HTTP 402).", iteration);
            return new PieceResult(PieceState.NoCredit, null, null, null, true);
        }
        catch (Exception ex)
        {
            logger.LogWarning("Style edit in iteration {Iteration} failed: {Error}", iteration, ex.ToRedactedLogText());
            return PieceResult.Failed(null);
        }
    }

    private PieceResult Unusable(int iteration, string detail, string? provider)
    {
        logger.LogWarning("Style edit in iteration {Iteration}: the answer cannot be used ({Detail}, provider {Provider}).",
            iteration, detail, provider ?? "unknown");
        return PieceResult.Failed(provider);
    }

    private static string Effort(string? configured)
    {
        var effort = configured?.Trim();
        return StylePassStartupCheck.IsAllowedEffort(effort) ? effort! : ReasoningEffortFallback;
    }

    private void RecordCost(LlmResponse response, string model, int iteration, Tally tally)
    {
        if (response.CostUsd is { } reported)
            tally.Add(reported);
        if (costs is null)
            return;

        var usage = response.TokenUsage;
        var costEur = response.CostUsd is { } usd ? pricing?.ConvertUsdToEur(usd) : null;
        costEur ??= pricing?.CalculateCostEur(model, usage.InputTokens, usage.OutputTokens, ModelMatrix.OpenRouter,
            usage.CachedInputTokens ?? 0);
        costs.RecordActorCost(iteration, ActorType.StyleEditor, profile.Name, model, usage.InputTokens, usage.OutputTokens, costEur,
            providerName: ModelMatrix.OpenRouter, cachedInputTokens: usage.CachedInputTokens ?? 0,
            reasoningTokens: usage.ReasoningTokens ?? 0);
    }

    private static string ReadPrompt()
    {
        using var stream = typeof(StyleEditor).Assembly.GetManifestResourceStream(PromptResourceName)
            ?? throw new InvalidOperationException($"The embedded prompt '{PromptResourceName}' is missing.");
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    private enum PieceState { Answered, Skipped, Failed, NoCredit }

    private sealed record PieceResult(PieceState State, string? Text, string? Classification, string? Provider, bool Sent)
    {
        public static PieceResult Skipped { get; } = new(PieceState.Skipped, null, null, null, false);

        public static PieceResult Failed(string? provider) => new(PieceState.Failed, null, null, provider, true);
    }

    private sealed class Tally
    {
        private readonly Lock _gate = new();
        private volatile bool _stopped;

        public int Calls { get; private set; }

        public decimal? CostUsd { get; private set; }

        public string? Model { get; private set; }

        public bool Stopped => _stopped;

        public void Stop() => _stopped = true;

        public void Sending(string model)
        {
            lock (_gate)
            {
                Calls++;
                Model = model;
            }
        }

        public void Add(decimal costUsd)
        {
            lock (_gate)
                CostUsd = (CostUsd ?? 0m) + costUsd;
        }
    }
}
