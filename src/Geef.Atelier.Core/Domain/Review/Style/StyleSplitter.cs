using Geef.Atelier.Core.Configuration;
using Geef.Atelier.Core.Domain.Writing;

namespace Geef.Atelier.Core.Domain.Review.Style;

/// <summary>Splits a text into the pieces of several calls and into the sections that are checked and reverted.</summary>
public static class StyleSplitter
{
    /// <summary>What stands between two pieces when they are joined again.</summary>
    public const string PieceSeparator = "\n\n";

    /// <summary>
    /// Most sections of one edit; above it neighbouring sections of a piece are checked and reverted together, so that the checks of a
    /// text with very many headings stay fast.
    /// </summary>
    public const int MaxSections = 400;

    private const long MaxAnchorCells = 4_000_000;

    /// <summary>
    /// The pieces of <paramref name="text"/>, one per call; joined with <see cref="PieceSeparator"/> they give the text again, apart
    /// from blank lines at the cuts. A text up to <see cref="StylePassOptions.SplitAboveChars"/> is one piece. A longer one is cut at
    /// headings of the section level (<see cref="Sections"/>), a part that is still too long between paragraphs; code blocks and tables are never cut, so a piece
    /// can be longer than the limit.
    /// </summary>
    public static IReadOnlyList<string> Pieces(string text, StylePassOptions options)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(options);
        var limit = Math.Max(1, options.SplitAboveChars);
        if (text.Length <= limit)
            return [text];

        var lines = MarkdownBlocks.Lines(text);
        var level = SectionLevel(lines);
        var headingCuts = new List<int>();
        var paragraphCuts = new List<int>();
        var blank = false;
        foreach (var line in lines)
        {
            var isBlank = !line.InCode && line.Text.Trim().Length == 0;
            if (line.Start > 0 && level > 0 && line.HeadingLevel == level)
                headingCuts.Add(line.Start);
            if (blank && !isBlank && !(line.InCode && !IsFenceOpening(line)))
                paragraphCuts.Add(line.Start);
            blank = isBlank;
        }

        var parts = new List<(int Start, int End)>();
        foreach (var (start, end) in Ranges(0, text.Length, headingCuts))
        {
            if (end - start <= limit)
                parts.Add((start, end));
            else
                parts.AddRange(Ranges(start, end, paragraphCuts));
        }

        var pieces = new List<string>();
        var from = parts[0].Start;
        var to = parts[0].End;
        foreach (var (start, end) in parts.Skip(1))
        {
            if (end - from <= limit)
            {
                to = end;
                continue;
            }
            Add(pieces, text[from..to]);
            (from, to) = (start, end);
        }
        Add(pieces, text[from..to]);
        return pieces;
    }

    /// <summary>
    /// The sections of the edited text. <paramref name="originalPieces"/> and <paramref name="editedPieces"/> have the same number of
    /// entries, in order; every boundary between two pieces is also a boundary between two sections. A section reaches from one
    /// anchor to the next; anchors are the headings of the section level that stand word for word and in the same order in both
    /// texts. The section level is the highest heading level that occurs at least twice in the original (so a single title does not
    /// make the whole text one section), or the highest one when none occurs twice; headings above the first anchor without text of
    /// their own, such as the title, belong to the first section.
    /// </summary>
    public static IReadOnlyList<StyleSection> Sections(IReadOnlyList<string> originalPieces, IReadOnlyList<string> editedPieces)
    {
        ArgumentNullException.ThrowIfNull(originalPieces);
        ArgumentNullException.ThrowIfNull(editedPieces);
        if (originalPieces.Count != editedPieces.Count)
            throw new ArgumentException("There must be one edited piece for every original piece.", nameof(editedPieces));

        var level = SectionLevel([.. originalPieces.SelectMany(MarkdownBlocks.Lines)]);
        var pieces = new List<List<(string Original, string Edited)>>();
        for (var i = 0; i < originalPieces.Count; i++)
        {
            var original = originalPieces[i];
            var edited = editedPieces[i];
            var before = Anchors(original, level);
            var after = Anchors(edited, level);
            var common = Common(before, after);
            if (common.Count > 0 && IsOnlyHeadings(original[..before[common[0].Original].Start]))
                common.RemoveAt(0);

            var originalCuts = common.Select(c => before[c.Original].Start).ToList();
            var editedCuts = common.Select(c => after[c.Edited].Start).ToList();
            var originalParts = Split(original, originalCuts);
            var editedParts = Split(edited, editedCuts);
            pieces.Add([.. originalParts.Zip(editedParts).Where(p => p.First.Length > 0 || p.Second.Length > 0)]);
        }

        var group = Math.Max(1, (pieces.Sum(p => p.Count) + MaxSections - 1) / MaxSections);
        var sections = new List<StyleSection>();
        foreach (var parts in pieces)
        {
            foreach (var chunk in parts.Chunk(group))
            {
                sections.Add(new StyleSection(sections.Count, Join(chunk.Select(p => p.Original)), Join(chunk.Select(p => p.Edited))));
            }
        }
        var document = new List<StyleSection>(sections.Count);
        var shared = new StyleDocument(document);
        document.AddRange(sections.Select(s => s with { Document = shared }));
        return document;
    }

    private static string Join(IEnumerable<string> parts) => string.Join(PieceSeparator, parts.Where(p => p.Length > 0));

    /// <summary>Time limit of one call for a piece of <paramref name="chars"/> characters.</summary>
    public static TimeSpan CallLimit(int chars, StylePassOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var wanted = options.BaseTimeout + TimeSpan.FromSeconds(options.TimeoutPer1000Chars.TotalSeconds * Math.Max(0, chars) / 1000d);
        if (wanted > options.MaxTimeout)
            wanted = options.MaxTimeout;
        return wanted < options.BaseTimeout ? options.BaseTimeout : wanted;
    }

    private static bool IsFenceOpening(MarkdownLine line) => line.Text.TrimStart() is ['`', '`', '`', ..] or ['~', '~', '~', ..];

    private static int SectionLevel(IReadOnlyList<MarkdownLine> lines)
    {
        var levels = lines.Select(l => l.HeadingLevel).Where(l => l > 0).ToList();
        var repeated = levels.GroupBy(l => l).Where(g => g.Count() >= 2).Select(g => g.Key).ToList();
        return repeated.Count > 0 ? repeated.Min() : levels.DefaultIfEmpty(0).Min();
    }

    private static bool IsOnlyHeadings(string text)
    {
        var content = MarkdownBlocks.Lines(text).Where(l => l.InCode || l.Text.Trim().Length > 0).ToList();
        return content.Count > 0 && content.All(l => l.HeadingLevel > 0);
    }

    private static IEnumerable<(int Start, int End)> Ranges(int start, int end, List<int> cuts)
    {
        var from = start;
        foreach (var cut in cuts)
        {
            if (cut <= from || cut >= end)
                continue;
            yield return (from, cut);
            from = cut;
        }
        yield return (from, end);
    }

    private static void Add(List<string> pieces, string piece)
    {
        var trimmed = TrimBlankLines(piece);
        if (trimmed.Length > 0)
            pieces.Add(trimmed);
    }

    private static string TrimBlankLines(string value)
    {
        var start = 0;
        for (var i = 0; i < value.Length && char.IsWhiteSpace(value[i]); i++)
        {
            if (value[i] == '\n')
                start = i + 1;
        }
        return value[start..].TrimEnd();
    }

    private static List<(int Start, string Key)> Anchors(string text, int level) =>
        level == 0
            ? []
            : [.. MarkdownBlocks.Headings(text).Where(h => h.HeadingLevel == level).Select(h => (h.Start, QuoteVerifier.Normalize(h.Text).Trim()))];

    private static List<(int Original, int Edited)> Common(List<(int Start, string Key)> original, List<(int Start, string Key)> edited)
    {
        var result = new List<(int, int)>();
        if (original.Count == 0 || edited.Count == 0 || (long)original.Count * edited.Count > MaxAnchorCells)
            return result;

        var lengths = new int[original.Count + 1, edited.Count + 1];
        for (var i = original.Count - 1; i >= 0; i--)
        for (var j = edited.Count - 1; j >= 0; j--)
            lengths[i, j] = original[i].Key == edited[j].Key ? lengths[i + 1, j + 1] + 1 : Math.Max(lengths[i + 1, j], lengths[i, j + 1]);

        for (int i = 0, j = 0; i < original.Count && j < edited.Count;)
        {
            if (original[i].Key == edited[j].Key)
                result.Add((i++, j++));
            else if (lengths[i + 1, j] >= lengths[i, j + 1])
                i++;
            else
                j++;
        }
        return result;
    }

    private static List<string> Split(string text, List<int> cuts)
    {
        var parts = new List<string>(cuts.Count + 1);
        var from = 0;
        foreach (var cut in cuts)
        {
            parts.Add(TrimBlankLines(text[from..cut]));
            from = cut;
        }
        parts.Add(TrimBlankLines(text[from..]));
        return parts;
    }
}
