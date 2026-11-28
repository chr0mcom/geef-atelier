namespace Geef.Atelier.Core.Domain.Writing;

/// <summary>
/// Paragraph-level LCS diff between two texts; a paragraph is a block between blank lines, trimmed. Memory stays bounded: equal
/// paragraphs at the start and the end are set aside, and when the rest would still need more than <see cref="MaxCells"/> cells, it is
/// compared as sets instead, so that a paragraph is added only when the original does not hold it and removed only when the new text
/// does not hold it.
/// </summary>
public static class ParagraphDiff
{
    /// <summary>Most cells of the table of the longest common subsequence.</summary>
    internal const long MaxCells = 4_000_000;

    /// <summary>Whether a paragraph stayed, was removed from the original or was added in the new text.</summary>
    public enum Op { Equal, Delete, Insert }

    /// <summary>One paragraph of the diff.</summary>
    public sealed record Chunk(Op Op, string Text);

    /// <summary>The paragraphs of <paramref name="original"/> and <paramref name="transformed"/> in the order of the diff.</summary>
    public static IReadOnlyList<Chunk> Compute(string original, string transformed)
    {
        var a = SplitParagraphs(original);
        var b = SplitParagraphs(transformed);

        var head = 0;
        while (head < a.Length && head < b.Length && string.Equals(a[head], b[head], StringComparison.Ordinal))
            head++;
        var tail = 0;
        while (tail < a.Length - head && tail < b.Length - head && string.Equals(a[^(tail + 1)], b[^(tail + 1)], StringComparison.Ordinal))
            tail++;

        var middleA = a[head..(a.Length - tail)];
        var middleB = b[head..(b.Length - tail)];
        var result = new List<Chunk>(Math.Max(a.Length, b.Length));
        result.AddRange(a.Take(head).Select(p => new Chunk(Op.Equal, p)));
        result.AddRange((long)(middleA.Length + 1) * (middleB.Length + 1) <= MaxCells ? LcsDiff(middleA, middleB) : SetDiff(middleA, middleB));
        result.AddRange(a.Skip(a.Length - tail).Select(p => new Chunk(Op.Equal, p)));
        return result;
    }

    private static List<Chunk> SetDiff(string[] a, string[] b)
    {
        var inA = a.ToHashSet(StringComparer.Ordinal);
        var inB = b.ToHashSet(StringComparer.Ordinal);
        var result = new List<Chunk>(a.Length + b.Length);
        var x = 0;
        for (var y = 0; y < b.Length; y++)
        {
            for (; x < a.Length && x <= y; x++)
            {
                if (!inB.Contains(a[x]))
                    result.Add(new Chunk(Op.Delete, a[x]));
            }
            result.Add(new Chunk(inA.Contains(b[y]) ? Op.Equal : Op.Insert, b[y]));
        }
        for (; x < a.Length; x++)
        {
            if (!inB.Contains(a[x]))
                result.Add(new Chunk(Op.Delete, a[x]));
        }
        return result;
    }

    private static string[] SplitParagraphs(string text) =>
        text.Split(["\r\n\r\n", "\n\n"], StringSplitOptions.RemoveEmptyEntries)
            .Select(p => p.Trim())
            .Where(p => p.Length > 0)
            .ToArray();

    private static List<Chunk> LcsDiff(string[] a, string[] b)
    {
        var n = a.Length;
        var m = b.Length;
        var lcs = new int[n + 1, m + 1];

        for (var i = n - 1; i >= 0; i--)
        for (var j = m - 1; j >= 0; j--)
            lcs[i, j] = string.Equals(a[i], b[j], StringComparison.Ordinal)
                ? 1 + lcs[i + 1, j + 1]
                : Math.Max(lcs[i + 1, j], lcs[i, j + 1]);

        var result = new List<Chunk>();
        var x = 0;
        var y = 0;

        while (x < n || y < m)
        {
            if (x < n && y < m && string.Equals(a[x], b[y], StringComparison.Ordinal))
            {
                result.Add(new Chunk(Op.Equal, a[x]));
                x++;
                y++;
            }
            else if (y < m && (x >= n || lcs[x, y + 1] >= lcs[x + 1, y]))
            {
                result.Add(new Chunk(Op.Insert, b[y]));
                y++;
            }
            else
            {
                result.Add(new Chunk(Op.Delete, a[x]));
                x++;
            }
        }

        return result;
    }
}
