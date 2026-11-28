using Geef.Atelier.Core.Domain.Crew.Models;
using Geef.Atelier.Core.Domain.Crew.Profiles;
using Geef.Atelier.Core.Domain.FactCheck;
using Geef.Atelier.Infrastructure.Llm;
using Geef.Atelier.Infrastructure.Pipeline.Direct.FactCheck;

namespace Geef.Atelier.Infrastructure.Pipeline.Review.Reviewers;

/// <summary>
/// Puts every call of the fact check through the gate of its provider and the budget of the run; the time limit of
/// <paramref name="inner"/> starts after the gate. A gate or gateway queue that stayed full comes back as
/// <see cref="LlmApiError.BackendUnavailableCode"/>, so that the unchanged fact check tries the other provider at once and does not
/// take the model for hanging. Without time or budget left no call is made and the code says why, which asks for no second attempt.
/// </summary>
internal sealed class GatedFactChecker(IFactChecker inner, IModelCallGate gate, IRunBudget budget) : IFactChecker
{
    /// <inheritdoc/>
    public async Task<FactCheckCall> CheckAsync(FactMaterial material, string draft, ReviewerProfile profile, TimeSpan timeout, int iteration, CancellationToken ct)
    {
        FactCheckCall NoCall(string errorCode) => new(null, null, 0, profile.Model, errorCode);

        var left = budget.TimeLeft(ModelSlot.FactReviewer);
        if (left <= LlmFactChecker.ProxyTimeoutMargin)
            return NoCall(RoleErrorCodes.OutOfTime);

        using var lease = await gate.EnterAsync(profile.Provider, left, ct);
        if (lease is null)
            return NoCall(LlmApiError.BackendUnavailableCode);

        left = budget.TimeLeft(ModelSlot.FactReviewer);
        if (left <= LlmFactChecker.ProxyTimeoutMargin)
            return NoCall(RoleErrorCodes.OutOfTime);
        if (!budget.TryTakeCall(ModelSlot.FactReviewer, FactCheckPrompts.System.Length + FactCheckPrompts.User(material, draft).Length))
            return NoCall(RoleErrorCodes.Budget);

        var call = await inner.CheckAsync(material, draft, profile, timeout < left ? timeout : left, iteration, ct);
        return call.Queued ? call with { ErrorCode = LlmApiError.BackendUnavailableCode } : call;
    }
}
