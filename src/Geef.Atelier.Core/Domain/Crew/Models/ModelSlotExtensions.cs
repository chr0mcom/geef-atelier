namespace Geef.Atelier.Core.Domain.Crew.Models;

/// <summary>Role semantics of <see cref="ModelSlot"/>.</summary>
public static class ModelSlotExtensions
{
    /// <summary>
    /// True for the slots that review drafts (including the helper used by lightweight reviewers). Their assignment prefers a vendor
    /// family other than the writer's, ahead of the matrix order. <see cref="ModelSlot.ReaderReviewer"/> and
    /// <see cref="ModelSlot.FidelityReviewer"/> are deliberately not among them, so that their first candidate keeps its place.
    /// </summary>
    public static bool IsReviewerRole(this ModelSlot slot) =>
        slot is ModelSlot.FactReviewer or ModelSlot.StyleReviewer or ModelSlot.DomainReviewer or ModelSlot.Helper
            or ModelSlot.RequirementsReviewer;
}
