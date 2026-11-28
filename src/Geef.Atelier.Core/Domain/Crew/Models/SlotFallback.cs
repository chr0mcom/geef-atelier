namespace Geef.Atelier.Core.Domain.Crew.Models;

/// <summary>The one substitute of a model role whose provider failed.</summary>
public static class SlotFallback
{
    /// <summary>
    /// The first candidate of <paramref name="slot"/> in <paramref name="domain"/>, in matrix order, that is served by another provider
    /// than <paramref name="failedProvider"/> and is not paid per token, or <c>null</c> when there is none (never one for
    /// <see cref="ModelSlot.StyleEditor"/>).
    /// </summary>
    public static ModelCandidate? For(ModelSlot slot, string failedProvider, ModelDomain domain) =>
        slot == ModelSlot.StyleEditor
            ? null
            : ModelMatrix.CandidatesFor(slot, domain)
                .FirstOrDefault(c => !c.IsPaid && !string.Equals(c.Provider, failedProvider, StringComparison.OrdinalIgnoreCase));
}
