using Geef.Atelier.Core.Configuration;

namespace Geef.Atelier.Core.Domain.Review.Style;

/// <summary>Checks the differences the fidelity comparison reports.</summary>
public static class FidelityFindingFilter
{
    /// <summary>
    /// The accepted violations, the losses that are only disclosed and the number of dropped reports.
    /// <paramref name="sections"/> are the sections that were compared, in the order in which they were numbered in the request:
    /// <see cref="FidelityDifference.Part"/> <c>n</c> is <c>sections[n - 1]</c> and 0 the whole text. A violation carries the
    /// <see cref="StyleSection.Index"/> of its section, or <see cref="StyleViolation.WholeText"/>.
    /// <paramref name="keepOrDrop"/> are the protected passages.
    /// </summary>
    public static (IReadOnlyList<StyleViolation> Violations, IReadOnlyList<string> Disclosed, int Dropped) Apply(
        IReadOnlyList<FidelityDifference> proposed, IReadOnlyList<StyleSection> sections, string original,
        ReviewRubric rubric, IReadOnlyList<string> keepOrDrop, StylePassOptions options) => throw new NotImplementedException();
}
