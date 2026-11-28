using Geef.Atelier.Core.Configuration;
using Geef.Atelier.Core.Domain.Checks;

namespace Geef.Atelier.Core.Domain.Review.Style;

/// <summary>The checks of a style edit without an AI model.</summary>
public static class StyleGuard
{
    /// <summary>The violations of one section.</summary>
    public static IReadOnlyList<StyleViolation> Compare(StyleSection section, StyleConstraints constraints, StylePassOptions options) =>
        throw new NotImplementedException();

    /// <summary>The violations of the assembled text as a whole: checks the best version passes and the assembled text does not.</summary>
    public static IReadOnlyList<StyleViolation> CheckWhole(string champion, string assembled, OrderConstraints constraints,
        bool revision, DerivedLength? length) => throw new NotImplementedException();

    /// <summary>The text from the sections, with the original of every section in <paramref name="reverted"/> (section indexes).</summary>
    public static string Assemble(IReadOnlyList<StyleSection> sections, IReadOnlySet<int> reverted) => throw new NotImplementedException();

    /// <summary>Number of headings of <paramref name="original"/> that <paramref name="delivered"/> no longer has.</summary>
    public static int RemovedHeadings(string original, string delivered) => throw new NotImplementedException();
}
