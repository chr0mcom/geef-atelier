using System.Collections.Concurrent;
using System.Text.Json;
using Geef.Atelier.Application.Pricing;
using Geef.Atelier.Core.Configuration;
using Geef.Atelier.Core.Domain;
using Geef.Atelier.Core.Domain.Checks;
using Geef.Atelier.Core.Domain.Crew.Models;
using Geef.Atelier.Core.Domain.Crew.Profiles;
using Geef.Atelier.Core.Domain.Review;
using Geef.Atelier.Infrastructure.Llm;
using Geef.Atelier.Infrastructure.Pipeline.Review;
using Geef.Atelier.Infrastructure.Pipeline.Review.Style;
using Geef.Atelier.Infrastructure.Pricing;
using Geef.Sdk.Context;
using Microsoft.Extensions.Logging.Abstractions;
using LedgerRound = Geef.Atelier.Infrastructure.Pipeline.Review.StyleRound;

namespace Geef.Atelier.Tests.Review.StyleRound;

internal static class StyleRoundDoubles
{
    public static readonly RoleProfile EditorProfile = new("style-editor", "Style editor", "Edits the wording.",
        ModelMatrix.OpenRouter, ModelMatrix.StyleEditorModel, null, ModelSlot.StyleEditor);

    public static ReviewRubric Rubric(params ReviewCriterion[] criteria) =>
        new("Brief", "Geschäftsbrief", "Mieterin", "Informieren", criteria, false, null, [], [], RubricOrigin.Advisor);

    public static ReviewCriterion Explicit(string id, string requirement, string? quote = null) =>
        new(id, CriterionKind.Explicit, requirement, quote, "advisor");

    public static StyleEditInput Input(int iteration = 3, int attempt = 1, OrderConstraints? constraints = null,
        bool revision = false, string? seed = null) =>
        new(iteration, attempt, constraints ?? OrderConstraints.None, revision, seed);

    public static ReviewFinding FactFinding(string excerpt, FindingDisposition disposition = FindingDisposition.Hint) =>
        new("F1", 1, FindingSource.Facts, "unsupported", null, excerpt, null, null, "Not backed.", null, FindingImpact.High,
            disposition, "facts:x");

    public static IRunContext Context(int iteration) => new RunContext().Set(GeefKeys.CurrentIteration, iteration);

    public static StyleEditor Editor(FakeStyleLedger ledger, ScriptedStyleClient client, FakeBudget? budget = null,
        IModelCallGate? gate = null, StylePassOptions? options = null, RecordingCosts? costs = null,
        RoleProfile? profile = null, FakeStyleResolver? resolver = null) =>
        new(profile ?? EditorProfile, resolver ?? new FakeStyleResolver(client), gate ?? new FakeGate(), budget ?? new FakeBudget(),
            ledger, options ?? new StylePassOptions(), new FixedPricing(), costs, NullLogger<StyleEditor>.Instance);

    public static LlmResponse Answer(string text, string finish = "stop", string? provider = "Morph", decimal? costUsd = 0.02m) => new()
    {
        Text = text,
        FinishReason = finish,
        Provider = provider,
        CostUsd = costUsd,
        TokenUsage = new LlmTokenUsage { InputTokens = 1000, OutputTokens = 3000, ReasoningTokens = 2000 },
    };

    public static string Envelope(string edited) => $"Einordnung: Brief | Eingriff: mittel, Floskeln\n---\n{edited}";
}

internal sealed class FakeStyleLedger : IStyleLedger
{
    private readonly List<LedgerRound> _rounds = [];

    public ReviewRubric? Rubric { get; set; } = StyleRoundDoubles.Rubric();

    public string ChampionText { get; set; } = string.Empty;

    public IReadOnlyList<ReviewFinding> ChampionFindings { get; set; } = [];

    public ReviewPredecessor? Predecessor { get; set; }

    public IReadOnlyList<LedgerRound> StyleRounds
    {
        get { lock (_rounds) return [.. _rounds]; }
    }

    public List<StyleAttempt> Attempts { get; } = [];

    public Dictionary<string, string> PromptVersions { get; } = [];

    public LedgerRound? StyleRoundFor(int iteration) =>
        StyleRounds.FirstOrDefault(r => r.Attempt.Iteration == iteration);

    public void Add(LedgerRound round)
    {
        lock (_rounds) _rounds.Add(round);
    }

    public void RecordStyleAttempt(StyleAttempt attempt)
    {
        Attempts.Add(attempt);
        Add(new LedgerRound(attempt));
    }

    public void RecordStyleGuard(int iteration, StyleGuardResult result) => Update(iteration, r => r with { Guard = result });

    public void RecordFidelity(int iteration, FidelityResult result) => Update(iteration, r => r with { Fidelity = result });

    public void RecordPromptVersion(string name, string version)
    {
        lock (PromptVersions) PromptVersions[name] = version;
    }

    private void Update(int iteration, Func<LedgerRound, LedgerRound> change)
    {
        lock (_rounds)
        {
            var index = _rounds.FindIndex(r => r.Attempt.Iteration == iteration);
            Assert.True(index >= 0, "no style round for the iteration");
            _rounds[index] = change(_rounds[index]);
        }
    }
}

internal sealed class FakeBudget : IRunBudget
{
    private int _calls;

    public Func<TimeSpan> Left { get; set; } = () => TimeSpan.FromMinutes(14);

    public bool Refuse { get; set; }

    public int StylePhaseStarts { get; private set; }

    public ConcurrentQueue<(ModelSlot Slot, int Chars)> Taken { get; } = new();

    public int ModelCalls => _calls;

    public long InputChars => Taken.Sum(t => (long)t.Chars);

    public TimeSpan Elapsed => TimeSpan.Zero;

    public void CountCall() => Interlocked.Increment(ref _calls);

    public bool TryTakeCall(ModelSlot slot, int inputChars)
    {
        if (Refuse)
            return false;
        Taken.Enqueue((slot, inputChars));
        Interlocked.Increment(ref _calls);
        return true;
    }

    public TimeSpan TimeLeft(ModelSlot slot) => Left();

    public void StartStylePhase() => StylePhaseStarts++;
}

internal sealed class FakeGate : IModelCallGate
{
    private int _inside;

    public Func<CancellationToken, Task>? BeforeEntry { get; set; }

    public bool Full { get; set; }

    public ConcurrentQueue<(string Provider, TimeSpan MaxWait)> Entries { get; } = new();

    public int Inside => _inside;

    public async Task<IDisposable?> EnterAsync(string provider, TimeSpan maxWait, CancellationToken ct)
    {
        Entries.Enqueue((provider, maxWait));
        if (BeforeEntry is not null)
            await BeforeEntry(ct);
        if (Full)
            return null;
        Interlocked.Increment(ref _inside);
        return new Releaser(() => Interlocked.Decrement(ref _inside));
    }

    private sealed class Releaser(Action release) : IDisposable
    {
        public void Dispose() => release();
    }
}

internal sealed class ScriptedStyleClient(Func<LlmRequest, int, CancellationToken, Task<LlmResponse>> answer) : ILlmClient
{
    private int _count;

    public ScriptedStyleClient(Func<LlmRequest, int, LlmResponse> answer)
        : this((request, n, _) => Task.FromResult(answer(request, n)))
    {
    }

    public ConcurrentQueue<LlmRequest> Requests { get; } = new();

    public Task<LlmResponse> CompleteAsync(LlmRequest request, CancellationToken cancellationToken)
    {
        Requests.Enqueue(request);
        return answer(request, Interlocked.Increment(ref _count), cancellationToken);
    }
}

internal sealed class FakeStyleResolver(ILlmClient client) : ILlmClientResolver
{
    public ConcurrentQueue<(string Provider, string Model, int? MaxTokens, string HttpClient)> Resolved { get; } = new();

    public (ILlmClient Client, string Model, int MaxTokens) ForProfile(string provider, string model, int? maxTokens) =>
        throw new InvalidOperationException("The style edit must use the client without automatic retries.");

    public (ILlmClient Client, string Model, int MaxTokens) ForProfile(string provider, string model, int? maxTokens, string httpClientName)
    {
        Resolved.Enqueue((provider, model, maxTokens, httpClientName));
        return (client, model, maxTokens ?? 0);
    }

    public bool SupportsStructuredOutputs(string providerName) => true;
}

internal sealed class FixedPricing : IPricingCatalog
{
    public decimal? CalculateCostEur(string modelName, int inputTokens, int outputTokens, string? providerName = null,
        int cachedInputTokens = 0) => 0.5m;

    public decimal? ConvertUsdToEur(decimal costUsd) => costUsd * 0.9m;
}

internal sealed class RecordingCosts : ICostAccumulator
{
    private readonly RunCostAccumulator _inner = new();

    public void RecordActorCost(int iterationNumber, ActorType actorType, string actorName, string modelName, int inputTokens,
        int outputTokens, decimal? costEur, string? providerName = null, int cachedInputTokens = 0, int reasoningTokens = 0) =>
        _inner.RecordActorCost(iterationNumber, actorType, actorName, modelName, inputTokens, outputTokens, costEur, providerName,
            cachedInputTokens, reasoningTokens);

    public IReadOnlyList<PendingActorCost> Flush() => _inner.Flush();
}

internal sealed class FakeRoleCaller(Func<RoleCall, string?> answer) : IRoleCaller
{
    public List<RoleCall> Calls { get; } = [];

    public string ErrorCode { get; set; } = RoleErrorCodes.Unreachable;

    public Task<RoleResult<T>> CallAsync<T>(RoleCall call, Func<string, T?> parse, CancellationToken ct) where T : class
    {
        Calls.Add(call);
        var json = answer(call);
        var value = json is null ? null : parse(json);
        return Task.FromResult(new RoleResult<T>(value, value is null ? ErrorCode : null, call.Profile.Model, call.Profile.Provider, 1));
    }
}

/// <summary>The twelve invented texts of the preliminary study and the 24 answers Kimi gave to them.</summary>
internal static class StyleCorpus
{
    private static readonly string Root = Path.Combine(AppContext.BaseDirectory, "Review", "Style", "Corpus");

    public static IEnumerable<string> Names() =>
        Directory.GetFiles(Path.Combine(Root, "aus"), "*.json").Select(f => Path.GetFileNameWithoutExtension(f)).Order(StringComparer.Ordinal);

    /// <summary>The text that was sent, the raw answer and the text after the separator line.</summary>
    public static (string Input, string Raw, string Edited) Load(string name)
    {
        using var answer = Read(Path.Combine(Root, "aus", name + ".json"));
        var source = answer.RootElement.GetProperty("input").GetString()!;
        var path = Path.Combine(Root, source);
        string input;
        if (source.EndsWith(".md", StringComparison.Ordinal))
        {
            input = File.ReadAllText(path);
        }
        else
        {
            using var earlier = Read(path);
            input = earlier.RootElement.GetProperty("edited").GetString()!;
        }
        return (input, answer.RootElement.GetProperty("text").GetString()!, answer.RootElement.GetProperty("edited").GetString()!);
    }

    private static JsonDocument Read(string path) => JsonDocument.Parse(File.ReadAllText(path));
}
