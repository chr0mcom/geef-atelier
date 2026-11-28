using System.Text.RegularExpressions;
using Geef.Atelier.Core.Domain.Writing;

namespace Geef.Atelier.Core.Domain.Review;

/// <summary>
/// Where a quote of a model was found. <see cref="Excerpt"/> is the passage of the text, <see cref="ParagraphIndex"/> the zero-based
/// index of the paragraph (a block between blank lines, as <see cref="Writing.ParagraphDiff"/> counts them) in which it starts,
/// <c>-1</c> when nothing was found; <see cref="Exact"/> only for a word-for-word or normalized match.
/// </summary>
public sealed record QuoteHit(bool Found, string? Excerpt, int ParagraphIndex, bool Exact);

/// <summary>
/// Finds quotes of models in a text, tolerant of inline markup and ellipses. A passage found only approximately counts only when it
/// holds the same digit sequences in the same order as the quote, so that a long quote with a wrong figure is never taken as proof.
/// </summary>
public static partial class QuoteMatcher
{
    /// <summary>Longest quote that is looked up; models quote at most a few sentences.</summary>
    public const int MaxQuoteChars = 5_000;

    /// <summary>Most words of a quote that is looked up approximately.</summary>
    public const int MaxApproximateWords = 120;

    /// <summary>Most sentences a proof that joins passages from different places may hold (<see cref="LocateEvidence"/>).</summary>
    public const int MaxJoinedSentences = 6;

    private const string QuoteCharacters = "\"'„“”«»‚‘’‹›";

    private static readonly QuoteHit NotFound = new(false, null, -1, false);

    [GeneratedRegex(@"\[\s*(?:…|\.\.\.)\s*\]|\(\s*(?:…|\.\.\.)\s*\)|…|\.{3,}", RegexOptions.CultureInvariant)]
    private static partial Regex EllipsisPattern();

    /// <summary>Looks for <paramref name="quote"/> in <paramref name="text"/>.</summary>
    public static QuoteHit Locate(string text, string? quote) => Find(text, quote).Hit;

    /// <summary><paramref name="text"/> without inline markup, leading heading, quotation and list marks.</summary>
    public static string StripInlineMarkup(string text) => StrippedText.Of(text ?? string.Empty, true).Text;

    /// <summary>Like <see cref="Locate"/>, with the ranges of the original that were found (one per part of an elided quote).</summary>
    internal static (QuoteHit Hit, IReadOnlyList<(int Start, int End)> Ranges) Find(string? text, string? quote)
    {
        if (string.IsNullOrEmpty(text) || string.IsNullOrWhiteSpace(quote) || quote.Length > MaxQuoteChars || !quote.Any(char.IsLetterOrDigit))
            return (NotFound, []);

        var trimmed = quote.Trim();
        var parts = EllipsisPattern().Split(trimmed).Select(p => p.Trim()).Where(p => p.Any(char.IsLetterOrDigit)).ToList();
        var elided = EllipsisPattern().IsMatch(trimmed);

        if (FindWords(text, trimmed) is { } whole)
            return Result(text, [whole], true);

        if (elided)
        {
            if (parts.Count == 1)
                return Find(text, parts[0]);
            return FindParts(text, parts);
        }

        return FindLoosely(text, trimmed);
    }

    /// <summary>
    /// Like <see cref="Locate"/>, for the passage a reviewer names as proof that a point is met: such a proof may join sentences from
    /// different places. It then counts only when every one of them is a whole sentence of <paramref name="text"/>, word for word,
    /// from its first word to its end mark. Never use it to prove a violation or to take a requirement from a request.
    /// </summary>
    public static QuoteHit LocateEvidence(string text, string? quote)
    {
        var hit = Locate(text, quote);
        return hit.Found || string.IsNullOrEmpty(text) || string.IsNullOrWhiteSpace(quote) || quote.Length > MaxQuoteChars
            ? hit
            : FindWholeSentences(text, quote.Trim());
    }

    private static QuoteHit FindWholeSentences(string text, string quote)
    {
        var sentences = SentenceBreak().Split(quote).Select(s => s.Trim()).Where(s => s.Length > 0).ToList();
        if (sentences.Count < 2 || sentences.Count > MaxJoinedSentences)
            return NotFound;

        var excerpts = new List<(int Start, int End)>();
        foreach (var sentence in sentences)
        {
            var bare = sentence.Trim(QuoteCharacters.ToCharArray());
            if (Words(bare) < QuoteVerifier.MinWords || !".!?".Contains(bare[^1])
                || FindWords(text, bare) is not { } range || !IsWholeSentence(text, range))
                return NotFound;
            excerpts.Add(range);
        }

        var ordered = excerpts.Distinct().OrderBy(r => r.Start).ToList();
        var joined = string.Join(" … ", ordered.Select(r => text[r.Start..EndOfSentence(text, r.End)].Trim()));
        return new QuoteHit(true, joined, ParagraphAt(Paragraphs.Of(text), ordered[0].Start), false);
    }

    private static bool IsWholeSentence(string text, (int Start, int End) range)
    {
        var before = range.Start - 1;
        while (before >= 0 && text[before] != '\n' && (char.IsWhiteSpace(text[before]) || OpeningMarks.Contains(text[before])))
            before--;
        var startsClean = before < 0 || text[before] == '\n' || ".!?:".Contains(text[before]) && !EndsAbbreviation(text, before);

        var end = EndOfSentence(text, range.End);
        var last = end - 1;
        while (last >= range.Start && QuoteCharacters.Contains(text[last]))
            last--;
        if (!startsClean || last < range.Start || !".!?".Contains(text[last]) || EndsAbbreviation(text, last))
            return false;
        var after = end;
        while (after < text.Length && text[after] != '\n' && (char.IsWhiteSpace(text[after]) || OpeningMarks.Contains(text[after])))
            after++;
        return after >= text.Length || text[after] == '\n' || char.IsUpper(text[after]);
    }

    private static int EndOfSentence(string text, int end)
    {
        while (end < text.Length && (".!?".Contains(text[end]) || QuoteCharacters.Contains(text[end]) || text[end] is '*' or '_'))
            end++;
        return end;
    }

    private static bool EndsAbbreviation(string text, int dot)
    {
        if (text[dot] != '.')
            return false;
        var letters = 0;
        var position = dot - 1;
        while (position >= 0 && char.IsLetter(text[position]))
        {
            letters++;
            position--;
        }
        if (letters > 0)
            return letters < MinLettersBeforeSentenceEnd;
        var digits = 0;
        while (position >= 0 && char.IsDigit(text[position]))
        {
            digits++;
            position--;
        }
        return digits is > 0 and <= MaxOrdinalDigits;
    }

    private const int MinLettersBeforeSentenceEnd = 3;

    private const int MaxOrdinalDigits = 2;

    private const string OpeningMarks = "\"'„“«»‚‘‹*_-#>";

    [GeneratedRegex(@"(?<=[.!?][""“”»«']?)\s+(?=[""„“«»']?\p{Lu})", RegexOptions.CultureInvariant)]
    private static partial Regex SentenceBreak();

    private static (int Start, int End)? FindWords(string text, string quote)
    {
        foreach (var candidate in Candidates(quote))
        {
            foreach (var lists in new[] { false, true })
            {
                var haystack = StrippedText.Of(text, lists);
                var needle = Needle(candidate, lists);
                if (needle.Length > 0 && WholeWords(haystack.Normalized, needle, 0) is { } position
                    && ToOriginal(haystack, position, needle.Length) is { } range)
                    return range;
            }
        }
        return null;
    }

    private static IEnumerable<string> Candidates(string quote)
    {
        yield return quote;
        var tagged = quote.Replace("‹/", "</", StringComparison.Ordinal);
        tagged = DefusedTag().Replace(tagged, "<$1");
        if (tagged != quote)
            yield return tagged;
        var bare = tagged.TrimEnd().TrimEnd('.', ',', ';', ':', '!', '?').TrimEnd();
        if (bare.Length > 2 && QuoteCharacters.Contains(bare[0]) && QuoteCharacters.Contains(bare[^1]))
            bare = bare[1..^1].Trim().TrimEnd('.', ',', ';', ':', '!', '?').TrimEnd();
        if (bare != tagged && bare.Any(char.IsLetterOrDigit))
            yield return bare;
    }

    [GeneratedRegex(@"‹(?=[\p{L}_])(\p{L}*)", RegexOptions.CultureInvariant)]
    private static partial Regex DefusedTag();

    private static string Needle(string quote, bool lists) => QuoteVerifier.Normalize(StrippedText.Uncached(quote, lists).Text).Trim();

    private static int? WholeWords(string normalized, string needle, int from)
    {
        if (from >= normalized.Length)
            return null;
        var position = normalized.IndexOf(needle, from, StringComparison.OrdinalIgnoreCase);
        while (position >= 0)
        {
            var end = position + needle.Length;
            var startsClean = position == 0 || !char.IsLetterOrDigit(needle[0]) || !char.IsLetterOrDigit(normalized[position - 1]);
            var endsClean = end >= normalized.Length || !char.IsLetterOrDigit(needle[^1]) || !char.IsLetterOrDigit(normalized[end]);
            if (startsClean && endsClean && !InsideNumber(normalized, position, end))
                return position;
            position = normalized.IndexOf(needle, position + 1, StringComparison.OrdinalIgnoreCase);
        }
        return null;
    }

    private static bool InsideNumber(string text, int start, int end)
    {
        var continuesBefore = start >= 2 && char.IsDigit(text[start]) && text[start - 1] is '.' or ',' && char.IsDigit(text[start - 2]);
        var continuesAfter = end + 1 < text.Length && char.IsDigit(text[end - 1]) && text[end] is '.' or ',' && char.IsDigit(text[end + 1]);
        return continuesBefore || continuesAfter;
    }

    private static (int Start, int End)? ToOriginal(StrippedText haystack, int position, int length)
    {
        var (start, size) = QuoteVerifier.SourceRange(haystack.Text, new QuoteMatch(QuoteMatchKind.Normalized, position, length, 1));
        if (size == 0)
            return null;
        var range = haystack.OriginalRange(start, size);
        return range.End > range.Start ? range : null;
    }

    private static (QuoteHit, IReadOnlyList<(int, int)>) FindParts(string text, List<string> parts)
    {
        var required = parts.Where(p => Words(p) >= QuoteVerifier.MinWords).ToList();
        if (required.Count == 0)
            return (NotFound, []);

        foreach (var lists in new[] { false, true })
        {
            var haystack = StrippedText.Of(text, lists);
            var ranges = new List<(int Start, int End)>();
            var from = 0;
            foreach (var part in required)
            {
                var found = false;
                foreach (var candidate in Candidates(part))
                {
                    var needle = Needle(candidate, lists);
                    if (needle.Length == 0 || WholeWords(haystack.Normalized, needle, from) is not { } position
                        || ToOriginal(haystack, position, needle.Length) is not { } range)
                        continue;
                    ranges.Add(range);
                    from = position + needle.Length;
                    found = true;
                    break;
                }
                if (!found)
                    break;
            }
            if (ranges.Count == required.Count)
                return Result(text, ranges, true);
        }
        return (NotFound, []);
    }

    private static (QuoteHit, IReadOnlyList<(int, int)>) FindLoosely(string text, string quote)
    {
        foreach (var lists in new[] { false, true })
        {
            var haystack = StrippedText.Of(text, lists);
            var needle = StrippedText.Uncached(quote, lists).Text.Trim();
            var words = Words(needle);
            if (QuoteVerifier.Normalize(needle).Length < QuoteVerifier.MinChars || words < QuoteVerifier.MinWords)
                continue;
            var match = QuoteVerifier.Find(haystack.Text, needle, allowApproximate: words <= MaxApproximateWords);
            if (!match.IsFound)
                continue;
            var (start, size) = QuoteVerifier.SourceRange(haystack.Text, match);
            if (size == 0)
                continue;
            var end = start + size;
            while (start > 0 && char.IsLetterOrDigit(haystack.Text[start]) && char.IsLetterOrDigit(haystack.Text[start - 1]))
                start--;
            while (end < haystack.Text.Length && char.IsLetterOrDigit(haystack.Text[end - 1]) && char.IsLetterOrDigit(haystack.Text[end]))
                end++;
            if (match.Kind == QuoteMatchKind.Approximate && !SameDigits(needle, haystack.Text[start..end]))
                continue;
            var range = haystack.OriginalRange(start, end - start);
            if (range.End > range.Start)
                return Result(text, [range], false);
        }
        return (NotFound, []);
    }

    private static bool SameDigits(string quote, string located) => DigitRuns(quote).SequenceEqual(DigitRuns(located), StringComparer.Ordinal);

    private static IEnumerable<string> DigitRuns(string value) => DigitRun().Matches(QuoteVerifier.Normalize(value)).Select(m => m.Value);

    [GeneratedRegex(@"\d+", RegexOptions.CultureInvariant)]
    private static partial Regex DigitRun();

    private static int Words(string value) =>
        value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Count(w => w.Any(char.IsLetterOrDigit));

    private static (QuoteHit, IReadOnlyList<(int, int)>) Result(string text, IReadOnlyList<(int Start, int End)> ranges, bool exact)
    {
        var paragraphs = Paragraphs.Of(text);
        var first = ParagraphAt(paragraphs, ranges[0].Start);
        var last = ParagraphAt(paragraphs, Math.Max(ranges[^1].Start, ranges[^1].End - 1));
        var excerpt = ranges.Count == 1 || first == last
            ? text[ranges[0].Start..ranges[^1].End].Trim()
            : string.Join(" … ", ranges.Select(r => text[r.Start..r.End].Trim()));
        return (new QuoteHit(true, excerpt, first, exact), ranges);
    }

    private static int ParagraphAt(IReadOnlyList<TextParagraph> paragraphs, int position)
    {
        int low = 0, high = paragraphs.Count - 1, found = 0;
        while (low <= high)
        {
            var middle = (low + high) >> 1;
            if (paragraphs[middle].Start <= position)
            {
                found = middle;
                low = middle + 1;
            }
            else
            {
                high = middle - 1;
            }
        }
        return found;
    }
}
