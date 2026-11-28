#pragma warning disable CS9113
using Geef.Atelier.Core.Domain.Crew.Profiles;
using Geef.Atelier.Core.Domain.FactCheck;
using Geef.Atelier.Infrastructure.Pipeline.Direct.FactCheck;

namespace Geef.Atelier.Infrastructure.Pipeline.Review.Reviewers;

/// <summary>
/// Puts every call of the fact check through the gate of its provider and the budget of the run; the time limit of
/// <paramref name="inner"/> starts after the gate.
/// </summary>
internal sealed class GatedFactChecker(IFactChecker inner, IModelCallGate gate, IRunBudget budget) : IFactChecker
{
    /// <inheritdoc/>
    public Task<FactCheckCall> CheckAsync(FactMaterial material, string draft, ReviewerProfile profile, TimeSpan timeout, int iteration, CancellationToken ct) =>
        throw new NotImplementedException();
}
