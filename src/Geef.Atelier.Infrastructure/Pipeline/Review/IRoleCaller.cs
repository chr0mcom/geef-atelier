using Geef.Atelier.Core.Domain;
using Geef.Atelier.Core.Domain.Crew.Models;
using Geef.Atelier.Core.Domain.Crew.Profiles;
using Geef.Atelier.Infrastructure.Llm;

namespace Geef.Atelier.Infrastructure.Pipeline.Review;

/// <summary>The one way the new gateway roles (advisors, requirements, reader, fidelity) call a model.</summary>
internal interface IRoleCaller
{
    /// <summary>
    /// One structured call of <paramref name="call"/>, read with <paramref name="parse"/> (<c>null</c> = the JSON is unusable). The
    /// call passes the gate of its provider; its time limit starts afterwards and is cut to the remaining time of the run. After an
    /// unreachable provider, a queue timeout, a time limit, no JSON, unusable JSON or a refusal there is at most one second attempt
    /// with the substitute of the slot at another provider (not when <see cref="RoleCall.AllowFallback"/> is false). Costs are
    /// booked and calls counted per call. Failures come back as <see cref="RoleResult{T}.ErrorCode"/>, never as an exception; only
    /// the cancellation of <paramref name="ct"/> is thrown. Neither prompts nor answers are logged.
    /// </summary>
    Task<RoleResult<T>> CallAsync<T>(RoleCall call, Func<string, T?> parse, CancellationToken ct) where T : class;
}

/// <summary>
/// One call of a role. <see cref="Slot"/> selects the substitute, <see cref="Tool"/> the structured output (its name is the schema
/// name), <see cref="Timeout"/> and <see cref="FallbackTimeout"/> the limits of the first and second attempt, <see cref="Iteration"/>
/// and <see cref="Actor"/> where the cost is booked, under the name of <see cref="Profile"/>.
/// </summary>
internal sealed record RoleCall(RoleProfile Profile, ModelSlot Slot, string System, string User, LlmTool Tool, int MaxTokens,
    string? ReasoningEffort, TimeSpan Timeout, TimeSpan FallbackTimeout, int Iteration, ActorType Actor, bool AllowFallback = true);

/// <summary>
/// The outcome of a role call: the parsed value or, with <c>null</c>, one of <see cref="RoleErrorCodes"/> from the last attempt;
/// the model and provider of the last attempt and the number of calls made.
/// </summary>
internal sealed record RoleResult<T>(T? Value, string? ErrorCode, string Model, string Provider, int Calls) where T : class;

/// <summary>Values of <see cref="RoleResult{T}.ErrorCode"/>.</summary>
internal static class RoleErrorCodes
{
    /// <summary>No slot became free in time, at the own gate or at the gateway.</summary>
    public const string QueueTimeout = "queue_timeout";

    /// <summary>The call ran into its time limit.</summary>
    public const string Timeout = "timeout";

    /// <summary>The provider could not be reached or answered with an error.</summary>
    public const string Unreachable = "unreachable";

    /// <summary>The model refused, or the gateway rejected the structured answer.</summary>
    public const string Refusal = "refusal";

    /// <summary>The answer holds no JSON.</summary>
    public const string NoJson = "no_json";

    /// <summary>The JSON does not hold what the schema asks for.</summary>
    public const string UnusableJson = "unusable_json";

    /// <summary>The call or input budget of the run is used up; no call was made.</summary>
    public const string Budget = "budget";

    /// <summary>No time of the run is left; no call was made.</summary>
    public const string OutOfTime = "out_of_time";
}
