using Geef.Atelier.Application.Pricing;
using Geef.Atelier.Core.Configuration;
using Geef.Atelier.Core.Domain;
using Geef.Atelier.Core.Domain.Checks;
using Geef.Atelier.Core.Domain.Crew.Profiles;
using Geef.Atelier.Core.Domain.Review;
using Geef.Atelier.Core.Domain.Sources;
using Geef.Atelier.Core.Domain.Warnings;
using Geef.Atelier.Core.Domain.Writing;
using Geef.Atelier.Infrastructure.Llm;
using Geef.Atelier.Infrastructure.Pipeline.Direct.FactCheck;
using Geef.Atelier.Infrastructure.Pipeline.Review;
using Geef.Sdk.Context;
using Geef.Sdk.Providers;
using Geef.Sdk.Results;
using FindingSeverity = Geef.Sdk.Results.FindingSeverity;
using Microsoft.Extensions.Logging;

namespace Geef.Atelier.Infrastructure.Pipeline.Direct;

/// <summary>
/// Writer of the direct path. First pass: the request plus the order's files as background document; a CLI provider
/// writes into <c>draft.md</c> (seeded with a template to revise when there is one; in a run that changes an earlier version,
/// marked by <see cref="AtelierContextKeys.RevisionHint"/>, with <see cref="DirectWriterPrompts.RevisionInstruction"/>). Correction pass: only the
/// blocking findings of the automatic checks and of the fact check of the previous pass, never failures of the checks themselves.
/// The answer goes through <see cref="IWriterNotesSource"/>: the text without the notes block becomes the draft, the notes go
/// to <see cref="AtelierContextKeys.WriterNotes"/>; a correction without a block keeps the readable notes of the pass before
/// (<see cref="WriterNotesStatus.CarriedOver"/>), an unreadable block becomes a run warning.
/// An empty or unchanged answer is never accepted: the call is repeated once; if the first pass still has no text the
/// run stops with <see cref="DirectPathException.WriterReturnedNoText"/>, a correction pass keeps the previous text.
/// In document mode the call asks the cli-proxy not to fail over (another CLI cannot edit the same files); the
/// proxy's <c>empty_result</c> answer counts as no text, <c>backend_unavailable</c> stops the run at once with
/// <see cref="DirectPathException.WritingServiceBusy"/>.
/// After the first pass the input tokens are compared with the size of the files (<see cref="ReadEvidenceCheck"/>);
/// too few become the warning <see cref="PartialReadWarning"/>.
/// In a run with review rounds (<paramref name="review"/> set, then <paramref name="reviewOptions"/> too) <see cref="RunAsync"/> writes the
/// first draft only, with what the rubric says (<see cref="WriterGuidance"/>), within <see cref="ReviewOptions.WriterTimeLimit"/> for
/// all attempts; later versions come from <see cref="ReviseAsync"/>. Every call is counted against the run's budget.
/// </summary>
internal sealed class DirectWriterExecutor(
    ExecutorProfile profile,
    ILlmClientResolver resolver,
    IPricingCatalog? pricingCatalog,
    ICostAccumulator? costAccumulator,
    IRunWarningSink warningSink,
    Guid runId,
    ILogger logger,
    IWriterNotesSource notesSource,
    ReviewLedger? review = null,
    ReviewOptions? reviewOptions = null) : IExecutionStep
{
    /// <summary>Warning shown when the writer most likely searched the files instead of reading them.</summary>
    public const string PartialReadWarning = "Some of your files may not have been read in full.";

    /// <summary>Characters of the files sampled to guess their language for the token estimate.</summary>
    private const int LanguageSampleChars = 20_000;

    public async Task<ExecutionResult> RunAsync(IRunContext context, CancellationToken cancellationToken)
    {
        if (review is null)
            return await WriteAsync(context, cancellationToken);

        if (context.GetRequired(GeefKeys.CurrentIteration) != 1)
            throw new InvalidOperationException("In a run with review rounds only the first draft is written here.");

        using var own = new CancellationTokenSource((reviewOptions ?? new ReviewOptions()).WriterTimeLimit);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, own.Token);
        try
        {
            return await WriteAsync(context, linked.Token);
        }
        catch (OperationCanceledException) when (own.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning("Direct writer: the first draft was not written within its time limit.");
            throw new DirectPathException(DirectPathException.WritingTookTooLong);
        }
    }

    /// <summary>
    /// A revision or, for <see cref="RevisionPlan.Repair"/>, a targeted repair of <paramref name="baseText"/> for
    /// <paramref name="iteration"/>, within <paramref name="limit"/> for all attempts. An empty or unchanged answer is asked for once
    /// more; a text that stays as it was is <see cref="WriterPassOutcome.Unchanged"/> (it can be right, for example when every point
    /// only had to be checked), no text at all <see cref="WriterPassOutcome.NoText"/>. The notes of the base text are kept when the
    /// answer has no block. Failures of the service and the time limit (<see cref="TimeoutException"/>) are thrown.
    /// </summary>
    public async Task<WriterPass> ReviseAsync(IRunContext context, int iteration, string baseText, WriterNotesSplit? baseNotes,
        RevisionPlan plan, string lengthSentence, TimeSpan limit, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(plan);
        var brief = context.GetRequired(AtelierContextKeys.GroundedBrief);
        var bundle = context.TryGet(AtelierContextKeys.OrderSources, out var sources) && sources is not null ? sources : OrderSourceBundle.Empty;
        var (client, model, maxTokens) = resolver.ForProfile(profile.Provider, profile.Model, profile.MaxTokens);
        var documentMode = ModelNameNormalizer.IsCliProvider(profile.Provider);
        var writerNotes = notesSource.AsksForBlock;
        var arithmetic = writerNotes && context.TryGet(AtelierContextKeys.SourceArithmetic, out var totals) && totals is not null ? totals.Issues : [];
        var userPrompt = DirectWriterPrompts.Revision(brief, bundle, plan, documentMode, baseText, lengthSentence, writerNotes, arithmetic);
        var request = Request(model, DirectWriterPrompts.SystemPrompt(profile.SystemPrompt, documentMode), userPrompt, maxTokens,
            documentMode, baseText, bundle);

        using var own = new CancellationTokenSource(limit > TimeSpan.Zero ? limit : TimeSpan.Zero);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, own.Token);
        try
        {
            var response = await CompleteAndRecordAsync(client, request, iteration, linked.Token);
            var split = await SplitAsync(response, brief, linked.Token);
            var outcome = WriterPassOutcome.Written;

            if (IsNoText(split.Text, baseText))
            {
                LogNoText(response, model, iteration, attempt: 1);
                var first = split;
                response = await CompleteAndRecordAsync(
                    client, request with { UserPrompt = userPrompt + DirectWriterPrompts.RetryReminder(documentMode) }, iteration, linked.Token);
                split = await SplitAsync(response, brief, linked.Token);
                if (IsNoText(split.Text, baseText))
                {
                    LogNoText(response, model, iteration, attempt: 2);
                    var unchanged = !string.IsNullOrWhiteSpace(split.Text) ? split : !string.IsNullOrWhiteSpace(first.Text) ? first : null;
                    outcome = unchanged is null ? WriterPassOutcome.NoText : WriterPassOutcome.Unchanged;
                    split = (unchanged ?? first) with { Text = baseText };
                }
            }

            var fresh = outcome != WriterPassOutcome.NoText;
            if (split.Status == WriterNotesStatus.Absent && baseNotes is { Status: WriterNotesStatus.Ok or WriterNotesStatus.CarriedOver })
                split = CarryOver(baseNotes, split.Text);
            if (outcome == WriterPassOutcome.NoText)
                split = baseNotes is null ? new WriterNotesSplit(baseText, WriterNotes.Empty, writerNotes ? WriterNotesStatus.Absent : WriterNotesStatus.Off)
                    : CarryOver(baseNotes, baseText);
            if (fresh && split.Status == WriterNotesStatus.Unreadable)
                await warningSink.ReportAsync(runId, RunWarningSources.Llm, RunWarningCodes.WriterNotesUnreadable, WriterNotesWarningMessages.Unreadable, iteration, cancellationToken);

            var usage = response?.TokenUsage ?? new LlmTokenUsage { InputTokens = 0, OutputTokens = 0 };
            return new WriterPass(outcome, split, usage);
        }
        catch (OperationCanceledException) when (own.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            throw new TimeoutException("The revision was not written within its time limit.");
        }
    }

    private async Task<ExecutionResult> WriteAsync(IRunContext context, CancellationToken cancellationToken)
    {
        var brief = context.GetRequired(AtelierContextKeys.GroundedBrief);
        var iteration = context.GetRequired(GeefKeys.CurrentIteration);
        var bundle = context.TryGet(AtelierContextKeys.OrderSources, out var sources) && sources is not null
            ? sources
            : OrderSourceBundle.Empty;

        var (client, model, maxTokens) = resolver.ForProfile(profile.Provider, profile.Model, profile.MaxTokens);
        var documentMode = ModelNameNormalizer.IsCliProvider(profile.Provider);
        var systemPrompt = DirectWriterPrompts.SystemPrompt(profile.SystemPrompt, documentMode);

        var writerNotes = notesSource.AsksForBlock;
        var arithmetic = writerNotes && context.TryGet(AtelierContextKeys.SourceArithmetic, out var totals) && totals is not null ? totals.Issues : [];

        string userPrompt;
        string baseline;
        string? previous = null;
        if (iteration == 1)
        {
            var seed = context.TryGet(AtelierContextKeys.SeedDraft, out var s) && !string.IsNullOrWhiteSpace(s) ? s : null;
            var revision = context.TryGet(AtelierContextKeys.RevisionHint, out var hint) && !string.IsNullOrWhiteSpace(hint);
            userPrompt = DirectWriterPrompts.FirstPass(brief, bundle, documentMode, seed, writerNotes, arithmetic, revision,
                review is null ? null : Guidance(context, review, revision));
            baseline = seed ?? string.Empty;
        }
        else
        {
            previous = context.GetRequired(AtelierContextKeys.CurrentDraft);
            userPrompt = DirectWriterPrompts.Correction(brief, bundle, BlockingProblems(context), documentMode, previous, writerNotes, arithmetic);
            baseline = previous;
        }

        var request = Request(model, systemPrompt, userPrompt, maxTokens, documentMode, baseline, bundle);

        var response = await CompleteAndRecordAsync(client, request, iteration, cancellationToken);
        var split = await SplitAsync(response, brief, cancellationToken);
        var notes = new List<string>();
        var earlier = context.TryGet(AtelierContextKeys.WriterNotes, out var e) ? e : null;
        var fresh = true;

        if (IsNoText(split.Text, baseline))
        {
            LogNoText(response, model, iteration, attempt: 1);
            response = await CompleteAndRecordAsync(
                client, request with { UserPrompt = userPrompt + DirectWriterPrompts.RetryReminder(documentMode) }, iteration, cancellationToken);
            split = await SplitAsync(response, brief, cancellationToken);

            if (IsNoText(split.Text, baseline))
            {
                LogNoText(response, model, iteration, attempt: 2);
                if (previous is null)
                    throw new DirectPathException(DirectPathException.WriterReturnedNoText);
                split = earlier is null
                    ? new WriterNotesSplit(previous, WriterNotes.Empty, writerNotes ? WriterNotesStatus.Absent : WriterNotesStatus.Off)
                    : CarryOver(earlier, previous);
                fresh = false;
                notes.Add("correction returned no usable text twice; previous text kept");
            }
        }

        if (fresh && split.Status == WriterNotesStatus.Absent && earlier is { Status: WriterNotesStatus.Ok or WriterNotesStatus.CarriedOver })
            split = CarryOver(earlier, split.Text);
        if (fresh && split.Status == WriterNotesStatus.Unreadable)
            await warningSink.ReportAsync(runId, RunWarningSources.Llm, RunWarningCodes.WriterNotesUnreadable, WriterNotesWarningMessages.Unreadable, iteration, cancellationToken);
        if (writerNotes)
            notes.Add($"writer-notes status={split.Status} assumptions={split.Notes.Assumptions.Count} open_points={split.Notes.OpenPoints.Count} quotes={split.Notes.Quotes.Count}");

        var usage = response?.TokenUsage ?? new LlmTokenUsage { InputTokens = 0, OutputTokens = 0 };
        var updated = context
            .Set(AtelierContextKeys.CurrentDraft, split.Text)
            .Set(AtelierContextKeys.WriterNotes, split)
            .Set(AtelierContextKeys.TokenUsage, usage);

        if (iteration == 1 && documentMode && bundle.Mode == SourceUsageMode.FullText && bundle.ContextDocument.Length > 0)
        {
            var evidence = ReadEvidenceCheck.Evaluate(
                bundle.ContextDocument.Length,
                usage.InputTokens,
                ReadEvidenceCheck.CharactersPerTokenFor(LanguageSample(bundle)));
            if (evidence is not null)
            {
                updated = updated.Set(AtelierContextKeys.ReadEvidence, evidence);
                notes.Add($"read-evidence expected={evidence.ExpectedInputTokens} actual={evidence.ActualInputTokens} share={evidence.ReadShare}");
                if (!evidence.ReadInFull)
                    await warningSink.ReportAsync(runId, RunWarningSources.Llm, DirectWarningCodes.PartialRead, PartialReadWarning, iteration, cancellationToken);
            }
        }

        notes.Add($"tokens_in={usage.InputTokens} tokens_out={usage.OutputTokens}");
        return new ExecutionResult { UpdatedContext = updated, Notes = notes };
    }

    private static LlmRequest Request(string model, string systemPrompt, string userPrompt, int maxTokens, bool documentMode,
        string baseline, OrderSourceBundle bundle) => new()
    {
        Model = model,
        SystemPrompt = systemPrompt,
        UserPrompt = userPrompt,
        MaxTokens = maxTokens,
        DocumentMode = documentMode,
        Document = documentMode ? baseline : null,
        ContextDocument = documentMode && bundle.ContextDocument.Length > 0 ? bundle.ContextDocument : null,
        DisableFailover = documentMode,
    };

    private static WriterGuidance Guidance(IRunContext context, ReviewLedger ledger, bool revision)
    {
        var rubric = ledger.Rubric ?? RubricRules.Fallback(null);
        var constraints = context.TryGet(AtelierContextKeys.OrderConstraints, out var c) && c is not null ? c : OrderConstraints.None;
        var length = !revision && constraints.Length is { } asked ? asked : rubric.Length?.Band;
        return WriterGuidance.From(rubric, length, ledger.StyleUnavailable is null);
    }

    /// <summary>
    /// The problems of the previous pass the correction must fix: messages of the blocking findings of the automatic checks and for
    /// blocking findings of the fact check a fixed sentence built from their metadata (<see cref="DirectWriterPrompts.FactProblem"/>).
    /// Findings of other reviewers, findings that do not block (hints, shadow mode, source conflicts) and reports about checks that
    /// could not run are never passed on.
    /// </summary>
    internal static IReadOnlyList<string> BlockingProblems(IRunContext context)
    {
        if (!context.TryGet(GeefKeys.IterationHistory, out var history) || history is null || history.Records.Count == 0)
            return [];

        var forbidPlaceholders = context.TryGet(AtelierContextKeys.OrderConstraints, out var constraints) && constraints is { ForbidPlaceholders: true };
        return history.Records[^1].EvaluationResult.Reviews
            .Where(r => r.Decision != ReviewDecision.Failed)
            .SelectMany(r => r.Findings)
            .Where(f => f.Severity is FindingSeverity.Error or FindingSeverity.Critical)
            .Select(f => f.Category switch
            {
                DeterministicChecksReviewer.FindingCategory => f.Message,
                SourceFactCheckReviewer.FindingCategory => DirectWriterPrompts.FactProblem(f.Metadata, f.Message, forbidPlaceholders),
                _ => null,
            })
            .OfType<string>()
            .Distinct(StringComparer.Ordinal)
            .ToList();
    }

    private async Task<WriterNotesSplit> SplitAsync(LlmResponse? response, string brief, CancellationToken ct) =>
        await notesSource.SplitAsync(response?.Text ?? string.Empty, brief, ct);

    /// <summary>The notes of an earlier pass for <paramref name="text"/>, a pass without its own block; readable notes become <see cref="WriterNotesStatus.CarriedOver"/>.</summary>
    private static WriterNotesSplit CarryOver(WriterNotesSplit earlier, string text) =>
        earlier with { Text = text, Status = earlier.Status is WriterNotesStatus.Ok or WriterNotesStatus.CarriedOver ? WriterNotesStatus.CarriedOver : earlier.Status };

    /// <summary>True when <paramref name="text"/> is blank or, ignoring surrounding white space, equals what the writer was given.</summary>
    internal static bool IsNoText(string? text, string baseline) =>
        string.IsNullOrWhiteSpace(text)
        || (baseline.Length > 0 && string.Equals(text.Trim(), baseline.Trim(), StringComparison.Ordinal));

    private static string LanguageSample(OrderSourceBundle bundle)
    {
        var sample = string.Join('\n', bundle.Sources.Select(s => s.Text));
        return sample.Length <= LanguageSampleChars ? sample : sample[..LanguageSampleChars];
    }

    private void LogNoText(LlmResponse? response, string model, int iteration, int attempt) =>
        logger.LogWarning(
            "Direct writer returned no usable text (provider {Provider}, model {Model}, iteration {Iteration}, attempt {Attempt}, finish reason {FinishReason}, {Length} characters, tokens in {InputTokens}, out {OutputTokens}).",
            profile.Provider, model, iteration, attempt, response?.FinishReason.RedactSecrets() ?? LlmApiError.EmptyResultCode,
            response?.Text?.Length ?? 0, response?.TokenUsage.InputTokens ?? 0, response?.TokenUsage.OutputTokens ?? 0);

    /// <summary>Calls the writer; <c>null</c> when the cli-proxy reported an empty result.</summary>
    private async Task<LlmResponse?> CompleteAndRecordAsync(ILlmClient client, LlmRequest request, int iteration, CancellationToken cancellationToken)
    {
        LlmResponse response;
        try
        {
            response = await LlmResilience.ExecuteAsync(ct =>
            {
                review?.CountCall();
                return CompleteOrSignalAsync(client, request, ct);
            }, cancellationToken);
        }
        catch (ProxySignalException signal) when (signal.Code == LlmApiError.EmptyResultCode)
        {
            logger.LogWarning("Direct writer: the cli-proxy reported an empty result (iteration {Iteration}): {Detail}", iteration, signal.Detail);
            return null;
        }
        catch (ProxySignalException signal)
        {
            logger.LogWarning("Direct writer: the writing service is unavailable and failover to another model is not allowed (iteration {Iteration}): {Detail}", iteration, signal.Detail);
            throw new DirectPathException(DirectPathException.WritingServiceBusy);
        }

        if (costAccumulator is not null)
        {
            var costEur = pricingCatalog?.CalculateCostEur(
                request.Model, response.TokenUsage.InputTokens, response.TokenUsage.OutputTokens, profile.Provider,
                cachedInputTokens: response.TokenUsage.CachedInputTokens ?? 0);
            costAccumulator.RecordActorCost(
                iteration, ActorType.Executor, profile.Name, request.Model,
                response.TokenUsage.InputTokens, response.TokenUsage.OutputTokens, costEur,
                providerName: profile.Provider,
                cachedInputTokens: response.TokenUsage.CachedInputTokens ?? 0,
                reasoningTokens: response.TokenUsage.ReasoningTokens ?? 0);
        }

        return response;
    }

    private static async Task<LlmResponse> CompleteOrSignalAsync(ILlmClient client, LlmRequest request, CancellationToken ct)
    {
        try
        {
            return await client.CompleteAsync(request, ct);
        }
        catch (HttpRequestException ex) when (ex.ErrorCode() is LlmApiError.EmptyResultCode or LlmApiError.BackendUnavailableCode)
        {
            throw new ProxySignalException(ex.ErrorCode()!, ex.Message.RedactSecrets());
        }
    }

    /// <summary>
    /// A cli-proxy answer that must not be retried by <see cref="LlmResilience"/>: it carries no inner exception, so it
    /// never counts as transient. Handled in <see cref="CompleteAndRecordAsync"/>.
    /// </summary>
    private sealed class ProxySignalException(string code, string detail) : Exception(code)
    {
        public string Code { get; } = code;
        public string Detail { get; } = detail;
    }
}

/// <summary>How a revision of the writer ended.</summary>
internal enum WriterPassOutcome
{
    /// <summary>A new text.</summary>
    Written = 0,

    /// <summary>The text stayed word for word, also on the second request.</summary>
    Unchanged = 1,

    /// <summary>No text at all, also on the second request.</summary>
    NoText = 2,
}

/// <summary>The result of one revision: for anything but a new text, <see cref="Split"/> holds the base text.</summary>
internal sealed record WriterPass(WriterPassOutcome Outcome, WriterNotesSplit Split, LlmTokenUsage Usage);
