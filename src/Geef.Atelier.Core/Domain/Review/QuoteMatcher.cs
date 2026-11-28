namespace Geef.Atelier.Core.Domain.Review;

/// <summary>
/// Where a quote of a model was found. <see cref="Excerpt"/> is the passage of the text, <see cref="ParagraphIndex"/> the zero-based
/// index of the paragraph (a block between blank lines, as <see cref="Writing.ParagraphDiff"/> counts them) in which it starts,
/// <c>-1</c> when nothing was found; <see cref="Exact"/> only for a word-for-word or normalized match.
/// </summary>
public sealed record QuoteHit(bool Found, string? Excerpt, int ParagraphIndex, bool Exact);

/// <summary>Finds quotes of models in a text, tolerant of inline markup and ellipses.</summary>
public static class QuoteMatcher
{
    /// <summary>Looks for <paramref name="quote"/> in <paramref name="text"/>.</summary>
    public static QuoteHit Locate(string text, string? quote) => throw new NotImplementedException();

    /// <summary><paramref name="text"/> without inline markup, leading heading, quotation and list marks.</summary>
    public static string StripInlineMarkup(string text) => throw new NotImplementedException();
}
