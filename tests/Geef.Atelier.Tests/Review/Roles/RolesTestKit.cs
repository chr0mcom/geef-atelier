using Geef.Atelier.Application.Pricing;
using Geef.Atelier.Core.Configuration;
using Geef.Atelier.Core.Domain.Checks;
using Geef.Atelier.Core.Domain.Crew.Models;
using Geef.Atelier.Core.Domain.FactCheck;
using Geef.Atelier.Core.Domain.Review;
using Geef.Atelier.Core.Domain.Writing;
using Geef.Atelier.Infrastructure.Llm;
using Geef.Atelier.Infrastructure.Pipeline;
using Geef.Atelier.Infrastructure.Pipeline.Review;
using Geef.Sdk.Context;
using Geef.Sdk.Events;

namespace Geef.Atelier.Tests.Review.Roles;

/// <summary>A test of the roles that runs through the rules of Core; it is reported as pending while those are not implemented.</summary>
public sealed class RulesFactAttribute : FactAttribute
{
    private static readonly bool Implemented = Probe();

    public RulesFactAttribute()
    {
        if (!Implemented)
            Skip = "Pending integration: needs the review rules of Core.";
    }

    private static bool Probe()
    {
        try
        {
            RubricRules.Fallback(null);
            return true;
        }
        catch (NotImplementedException)
        {
            return false;
        }
    }
}

/// <summary>A clock that only moves when a test moves it.</summary>
internal sealed class ManualTime : TimeProvider
{
    private long _ticks;

    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    public override long GetTimestamp() => Interlocked.Read(ref _ticks);

    public void Advance(TimeSpan by) => Interlocked.Add(ref _ticks, by.Ticks);
}

internal sealed class FakeBudget : IRunBudget
{
    public TimeSpan Left { get; set; } = TimeSpan.FromMinutes(30);
    public bool Refuse { get; set; }
    public List<(ModelSlot Slot, int Chars)> Taken { get; } = [];
    public int ModelCalls => Taken.Count;
    public long InputChars => Taken.Sum(t => (long)t.Chars);
    public TimeSpan Elapsed => TimeSpan.Zero;
    public void CountCall() => Taken.Add((ModelSlot.Executor, 0));

    public bool TryTakeCall(ModelSlot slot, int inputChars)
    {
        if (Refuse)
            return false;
        Taken.Add((slot, inputChars));
        return true;
    }

    public TimeSpan TimeLeft(ModelSlot slot) => Left;
    public void StartStylePhase() { }
}

/// <summary>Answers every role call with the scripted JSON, or fails it with the scripted code.</summary>
internal sealed class ScriptedRoleCaller : IRoleCaller
{
    public Queue<(string? Json, string? Error)> Answers { get; } = new();
    public List<RoleCall> Calls { get; } = [];
    public Exception? Throws { get; set; }

    public ScriptedRoleCaller Answer(string json)
    {
        Answers.Enqueue((json, null));
        return this;
    }

    public ScriptedRoleCaller Fail(string code)
    {
        Answers.Enqueue((null, code));
        return this;
    }

    public Task<RoleResult<T>> CallAsync<T>(RoleCall call, Func<string, T?> parse, CancellationToken ct) where T : class
    {
        ct.ThrowIfCancellationRequested();
        Calls.Add(call);
        if (Throws is not null)
            throw Throws;
        var (json, error) = Answers.Dequeue();
        var value = json is null ? null : parse(json);
        return Task.FromResult(new RoleResult<T>(value, value is null ? error ?? RoleErrorCodes.UnusableJson : null,
            call.Profile.Model, call.Profile.Provider, 1));
    }
}

internal sealed class ScriptedClient(Func<LlmRequest, CancellationToken, Task<LlmResponse>> answer) : ILlmClient
{
    public List<LlmRequest> Requests { get; } = [];

    public Task<LlmResponse> CompleteAsync(LlmRequest request, CancellationToken cancellationToken)
    {
        lock (Requests)
            Requests.Add(request);
        return answer(request, cancellationToken);
    }

    public static LlmResponse Response(string text, string? refusal = null) => new()
    {
        Text = text,
        Refusal = refusal,
        FinishReason = "stop",
        TokenUsage = new LlmTokenUsage { InputTokens = 100, OutputTokens = 10 },
    };

    public static ScriptedClient Saying(string text, string? refusal = null) => new((_, _) => Task.FromResult(Response(text, refusal)));

    public static ScriptedClient Throwing(Exception exception) => new((_, _) => Task.FromException<LlmResponse>(exception));
}

internal sealed class ProviderResolver(Dictionary<string, ILlmClient> clients) : ILlmClientResolver
{
    public (ILlmClient Client, string Model, int MaxTokens) ForProfile(string provider, string model, int? maxTokens) =>
        (clients.TryGetValue(provider, out var client) ? client : throw new InvalidOperationException("not configured"), model, maxTokens ?? 1000);

    public bool SupportsStructuredOutputs(string providerName) => true;
}

internal sealed class RecordingEvents : IGeefEventSink
{
    public List<IGeefEvent> Published { get; } = [];

    public ValueTask PublishAsync(IGeefEvent geefEvent, CancellationToken cancellationToken = default)
    {
        Published.Add(geefEvent);
        return ValueTask.CompletedTask;
    }
}

internal static class RolesTestKit
{
    public static ReviewLedger Ledger(ReviewOptions? review = null, StylePassOptions? style = null, TimeProvider? time = null,
        TimeSpan? reserve = null) =>
        new(Guid.NewGuid(), review ?? new ReviewOptions(), style ?? new StylePassOptions(), time ?? new ManualTime(),
            _ => reserve ?? TimeSpan.FromMinutes(8));

    public static ReviewRubric Rubric(params ReviewCriterion[] criteria) =>
        new("Notice", null, "Parents of the class", "They come to the evening.",
            criteria.Length == 0
                ? [new ReviewCriterion("C1", CriterionKind.Explicit, "The room is named.", "Raum 12", CriterionSources.Advisor)]
                : criteria,
            false, null, [], [], RubricOrigin.Advisor);

    public static ReviewFinding Finding(FindingSource source = FindingSource.Requirements,
        FindingDisposition disposition = FindingDisposition.Blocking, FindingImpact impact = FindingImpact.High,
        string fingerprint = "f", string? excerpt = "Der Abend ist im Raum.", bool checkPoint = false, int round = 1) =>
        new(ReviewFinding.UnassignedId, round, source, "code", null, excerpt, null, null, "A problem " + fingerprint, null,
            impact, disposition, fingerprint, checkPoint);

    public static ReviewRecord Record(int iteration, FindingSource source, params ReviewFinding[] findings) =>
        new(iteration, source.ToString(), source, ReviewerState.Answered, "model", findings, [],
            new Dictionary<string, FindingStatus>(), FindingCounters.None);

    public static FactMaterial Material(params FactSource[] files) =>
        new("Schreibe eine Einladung. Nenne den Raum 12.", [], [], null, files, FactCheckScope.Full,
            files.Length == 0 ? null : string.Join('\n', files.Select(f => $"{f.Id} \"{f.FileName}\"")));

    public static IRunContext Context(int iteration, string draft, FactMaterial? material = null, string? change = null, string? seed = null)
    {
        IRunContext context = new RunContext()
            .Set(GeefKeys.CurrentIteration, iteration)
            .Set(AtelierContextKeys.CurrentDraft, draft)
            .Set(AtelierContextKeys.FactMaterial, material ?? Material())
            .Set(AtelierContextKeys.OrderConstraints, OrderConstraints.None);
        if (change is not null)
            context = context.Set(AtelierContextKeys.RevisionHint, change);
        if (seed is not null)
            context = context.Set(AtelierContextKeys.SeedDraft, seed);
        return context;
    }
}
