using Geef.Atelier.Core.Configuration;

namespace Geef.Atelier.Core.Domain.Review.Style;

/// <summary>Splits a text into the pieces of several calls and into the sections that are checked and reverted.</summary>
public static class StyleSplitter
{
    /// <summary>What stands between two pieces when they are joined again.</summary>
    public const string PieceSeparator = "\n\n";

    /// <summary>
    /// The pieces of <paramref name="text"/>, one per call; joined with <see cref="PieceSeparator"/> they give the text again, apart
    /// from blank lines at the cuts. A text up to <see cref="StylePassOptions.SplitAboveChars"/> is one piece.
    /// </summary>
    public static IReadOnlyList<string> Pieces(string text, StylePassOptions options) => throw new NotImplementedException();

    /// <summary>
    /// The sections of the edited text. <paramref name="originalPieces"/> and <paramref name="editedPieces"/> have the same number of
    /// entries, in order; every boundary between two pieces is also a boundary between two sections.
    /// </summary>
    public static IReadOnlyList<StyleSection> Sections(IReadOnlyList<string> originalPieces, IReadOnlyList<string> editedPieces) =>
        throw new NotImplementedException();

    /// <summary>Time limit of one call for a piece of <paramref name="chars"/> characters.</summary>
    public static TimeSpan CallLimit(int chars, StylePassOptions options) => throw new NotImplementedException();
}
