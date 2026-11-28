using Geef.Atelier.Core.Domain.Writing;

namespace Geef.Atelier.Core.Domain.Review;

/// <summary>Which passages of a revised text are new or reworded, to attribute a finding to the new version or to both.</summary>
internal sealed class ChangedText
{
    private readonly string _revised;
    private readonly bool[] _changed;
    private readonly IReadOnlyList<TextParagraph> _paragraphs;
    private readonly string _unchanged;

    private ChangedText(string revised, bool[] changed, IReadOnlyList<TextParagraph> paragraphs)
    {
        _revised = revised;
        _changed = changed;
        _paragraphs = paragraphs;
        _unchanged = string.Join("\n\n", paragraphs.Where((_, i) => !changed[i]).Select(p => p.Text));
    }

    public static ChangedText Of(string original, string revised) =>
        new(revised, Paragraphs.Changed(original, revised), Paragraphs.Of(revised));

    /// <summary>
    /// True when a passage the finding quotes stands in a changed paragraph and in no unchanged one. A finding without a quote of the
    /// text is never attributed to the new version alone; for a contradiction either of the two passages counts.
    /// </summary>
    public bool OnlyInChangedPassage(ReviewFinding finding) =>
        QuoteOnlyInChanged(finding.Excerpt)
        || finding.Code == ReviewFindingCodes.Contradiction && QuoteOnlyInChanged(finding.Excerpt2);

    private bool QuoteOnlyInChanged(string? quote)
    {
        if (string.IsNullOrWhiteSpace(quote))
            return false;
        var (hit, ranges) = QuoteMatcher.Find(_revised, quote);
        if (!hit.Found || !ranges.Any(TouchesChanged))
            return false;
        return _unchanged.Length == 0 || QuoteMatcher.Locate(_unchanged, quote) is not { Found: true, Exact: true };
    }

    private bool TouchesChanged((int Start, int End) range)
    {
        for (var i = 0; i < _paragraphs.Count; i++)
        {
            if (_changed[i] && _paragraphs[i].Start < range.End && range.Start < _paragraphs[i].End)
                return true;
        }
        return false;
    }
}
