using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using Geef.Atelier.Core.Domain.Writing;

namespace Geef.Atelier.Core.Domain.Review;

/// <summary>
/// A text without inline markup, with the position of every kept character in the original, so that a passage found in the stripped
/// text can be cut out of the original word for word. The results of <see cref="Of"/> are kept only as long as the text itself lives.
/// </summary>
internal sealed partial class StrippedText
{
    private static readonly ConditionalWeakTable<string, StrippedText> PlainCache = [];
    private static readonly ConditionalWeakTable<string, StrippedText> ListsCache = [];

    private readonly int[] _map;
    private readonly List<(int Start, int End, int TextStart, int TextEnd)> _links;
    private string? _normalized;

    private StrippedText(string original, bool numberedLists, string text, int[] map, List<(int, int, int, int)> links)
    {
        Original = original;
        NumberedLists = numberedLists;
        Text = text;
        _map = map;
        _links = links;
    }

    public string Original { get; }

    public bool NumberedLists { get; }

    public string Text { get; }

    public string Normalized => _normalized ??= QuoteVerifier.Normalize(Text);

    [GeneratedRegex(@"!?\[([^\[\]\r\n]*)\]\([^()\r\n]*\)", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex LinkPattern();

    [GeneratedRegex(@"^[ \t]*(\d{1,3})[.)][ \t]+(?!(?:Januar|Jänner|Februar|März|April|Mai|Juni|Juli|August|September|Oktober|November|Dezember|January|February|March|May|June|July|October|December)\b)", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex NumberedPrefix();

    /// <summary>
    /// Without <c>*</c>, <c>_</c> and backticks, links reduced to their text, and without leading heading, quotation and bullet marks;
    /// with <paramref name="numberedLists"/> also without the numbers of numbered lists (at least two consecutive numbers, never a date).
    /// </summary>
    public static StrippedText Of(string text, bool numberedLists) =>
        (numberedLists ? ListsCache : PlainCache).GetValue(text, t => Build(t, numberedLists));

    /// <summary>Like <see cref="Of"/> without keeping the result, for short texts looked up once, such as a quote.</summary>
    public static StrippedText Uncached(string text, bool numberedLists) => Build(text, numberedLists);

    /// <summary>The range of the original that the range of the stripped text stands for, widened over adjacent inline markup.</summary>
    public (int Start, int End) OriginalRange(int start, int length)
    {
        if (length <= 0 || start < 0 || start + length > _map.Length)
            return (0, 0);
        var from = _map[start];
        var to = _map[start + length - 1] + 1;

        while (from > 0 && IsInlineMark(Original[from - 1]))
            from--;
        while (to < Original.Length && IsInlineMark(Original[to]))
            to++;

        foreach (var link in _links)
        {
            if (link.TextStart > to || link.TextEnd < from || link.End <= from || link.Start >= to)
                continue;
            from = Math.Min(from, link.Start);
            to = Math.Max(to, link.End);
        }

        return (from, to);
    }

    private static bool IsInlineMark(char c) => c is '*' or '_' or '`';

    private static StrippedText Build(string original, bool numberedLists)
    {
        var removed = new bool[original.Length];
        var links = new List<(int, int, int, int)>();
        if (original.Contains("](", StringComparison.Ordinal))
        {
            try
            {
                foreach (Match match in LinkPattern().Matches(original))
                {
                    var inner = match.Groups[1];
                    Mark(removed, match.Index, inner.Index);
                    Mark(removed, inner.Index + inner.Length, match.Index + match.Length);
                    links.Add((match.Index, match.Index + match.Length, inner.Index, inner.Index + inner.Length));
                }
            }
            catch (RegexMatchTimeoutException)
            {
                links.Clear();
            }
        }

        MarkLinePrefixes(original, removed, numberedLists);

        var builder = new StringBuilder(original.Length);
        var map = new int[original.Length];
        for (var i = 0; i < original.Length; i++)
        {
            if (removed[i] || IsInlineMark(original[i]))
                continue;
            map[builder.Length] = i;
            builder.Append(original[i]);
        }

        Array.Resize(ref map, builder.Length);
        return new StrippedText(original, numberedLists, builder.ToString(), map, links);
    }

    private static void Mark(bool[] removed, int from, int to)
    {
        for (var i = from; i < to; i++)
            removed[i] = true;
    }

    private static void MarkLinePrefixes(string text, bool[] removed, bool numberedLists)
    {
        var lines = new List<(int Start, int Content, int End)>();
        var start = 0;
        while (start <= text.Length)
        {
            var end = text.IndexOf('\n', start);
            if (end < 0)
                end = text.Length;
            var content = SkipPrefix(text, start, end);
            if (content > start)
                Mark(removed, start, content);
            lines.Add((start, content, end));
            start = end + 1;
        }

        if (!numberedLists)
            return;

        var numbered = new List<(int Line, int Number, int From, int Length)>();
        for (var i = 0; i < lines.Count; i++)
        {
            var (_, content, end) = lines[i];
            if (content >= end || !char.IsAsciiDigit(text[content]))
                continue;
            var match = NumberedPrefix().Match(text.Substring(content, Math.Min(end - content, 120)));
            if (match.Success)
                numbered.Add((i, int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture), content, match.Length));
        }

        for (var i = 0; i < numbered.Count; i++)
        {
            var current = numbered[i];
            var follows = i > 0 && Consecutive(numbered[i - 1].Number, current.Number) && current.Line - numbered[i - 1].Line <= 4;
            var followed = i + 1 < numbered.Count && Consecutive(current.Number, numbered[i + 1].Number) && numbered[i + 1].Line - current.Line <= 4;
            if (follows || followed)
                Mark(removed, current.From, current.From + current.Length);
        }
    }

    private static bool Consecutive(int first, int second) => second == first + 1 || first == 1 && second == 1;

    private static int SkipPrefix(string text, int start, int end)
    {
        var position = start;
        while (true)
        {
            var at = position;
            while (at < end && text[at] is ' ' or '\t')
                at++;
            if (at >= end)
                return position;
            if (text[at] == '>')
            {
                at++;
                while (at < end && text[at] is ' ' or '\t' or '>')
                    at++;
                position = at;
                continue;
            }
            if (text[at] == '#')
            {
                var hashes = at;
                while (hashes < end && text[hashes] == '#')
                    hashes++;
                if (hashes - at <= 6 && hashes < end && text[hashes] is ' ' or '\t')
                {
                    while (hashes < end && text[hashes] is ' ' or '\t')
                        hashes++;
                    position = hashes;
                    continue;
                }
                return position;
            }
            if (text[at] is '-' or '*' or '+' or '•' && at + 1 < end && text[at + 1] is ' ' or '\t')
            {
                at += 2;
                while (at < end && text[at] is ' ' or '\t')
                    at++;
                position = at;
                continue;
            }
            return position;
        }
    }
}
