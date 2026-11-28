namespace Geef.Atelier.Core.Domain.Crew.Models;

/// <summary>The one substitute of a model role whose provider failed.</summary>
public static class SlotFallback
{
    /// <summary>
    /// The next candidate of <paramref name="slot"/> in <paramref name="domain"/> served by another provider than
    /// <paramref name="failedProvider"/>, or <c>null</c> when there is none (never one for <see cref="ModelSlot.StyleEditor"/>).
    /// </summary>
    public static ModelCandidate? For(ModelSlot slot, string failedProvider, ModelDomain domain) => throw new NotImplementedException();
}
