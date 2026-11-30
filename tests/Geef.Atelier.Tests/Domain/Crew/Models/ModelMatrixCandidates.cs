using Geef.Atelier.Core.Domain.Crew.Models;

namespace Geef.Atelier.Tests.Domain.Crew.Models;

/// <summary>Every candidate of the model matrix, for tests that check or fake the model lists.</summary>
internal static class ModelMatrixCandidates
{
    /// <summary>Every distinct candidate across all slots and domains.</summary>
    public static IEnumerable<ModelCandidate> All { get; } =
        Enum.GetValues<ModelSlot>()
            .SelectMany(slot => Enum.GetValues<ModelDomain>().SelectMany(domain => ModelMatrix.CandidatesFor(slot, domain)))
            .Distinct()
            .ToList();
}
