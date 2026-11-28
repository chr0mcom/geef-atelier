namespace Geef.Atelier.Core.Domain.Review;

/// <summary>A line of a Markdown text with its position and whether it belongs to a fenced code block.</summary>
internal sealed record MarkdownLine(int Start, string Text, bool InCode)
{
    /// <summary>Level of a heading outside code (<c>1</c> to <c>6</c>), otherwise 0.</summary>
    public int HeadingLevel
    {
        get
        {
            if (InCode)
                return 0;
            var text = Text.TrimStart();
            if (Text.Length - text.Length > 3)
                return 0;
            var level = 0;
            while (level < text.Length && text[level] == '#')
                level++;
            return level is >= 1 and <= 6 && level < text.Length && text[level] is ' ' or '\t' ? level : 0;
        }
    }
}

/// <summary>Lines, headings and fenced code blocks of a Markdown text.</summary>
internal static class MarkdownBlocks
{
    public static IReadOnlyList<MarkdownLine> Lines(string text)
    {
        var lines = new List<MarkdownLine>();
        char fence = default;
        var fenceLength = 0;
        var start = 0;
        while (start <= text.Length)
        {
            var end = text.IndexOf('\n', start);
            if (end < 0)
                end = text.Length;
            var line = text[start..end].TrimEnd('\r');
            var (marker, length) = FenceOf(line);
            bool inCode;
            if (fenceLength == 0)
            {
                inCode = length >= 3;
                if (inCode)
                    (fence, fenceLength) = (marker, length);
            }
            else
            {
                inCode = true;
                if (marker == fence && length >= fenceLength && line.Trim().Length == length)
                    fenceLength = 0;
            }
            lines.Add(new MarkdownLine(start, line, inCode));
            start = end + 1;
        }
        return lines;
    }

    /// <summary>The text of every heading line outside code, in order.</summary>
    public static IReadOnlyList<MarkdownLine> Headings(string text) => [.. Lines(text).Where(l => l.HeadingLevel > 0)];

    /// <summary>The contents of the fenced code blocks, fence lines included.</summary>
    public static IReadOnlyList<string> CodeBlocks(string text)
    {
        var blocks = new List<string>();
        var current = new List<string>();
        char fence = default;
        var fenceLength = 0;
        foreach (var line in Lines(text))
        {
            if (!line.InCode)
                continue;
            var (marker, length) = FenceOf(line.Text);
            current.Add(line.Text.TrimEnd());
            if (fenceLength == 0)
            {
                (fence, fenceLength) = (marker, length);
            }
            else if (marker == fence && length >= fenceLength && line.Text.Trim().Length == length)
            {
                blocks.Add(string.Join('\n', current));
                current.Clear();
                fenceLength = 0;
            }
        }
        if (current.Count > 0)
            blocks.Add(string.Join('\n', current).TrimEnd());
        return blocks;
    }

    /// <summary>The text without its fenced code blocks.</summary>
    public static string WithoutCodeBlocks(string text) => string.Join('\n', Lines(text).Where(l => !l.InCode).Select(l => l.Text));

    private static (char Marker, int Length) FenceOf(string line)
    {
        var trimmed = line.TrimStart();
        if (line.Length - trimmed.Length > 3 || trimmed.Length < 3 || trimmed[0] is not ('`' or '~'))
            return (default, 0);
        var marker = trimmed[0];
        var length = 0;
        while (length < trimmed.Length && trimmed[length] == marker)
            length++;
        if (length < 3 || marker == '`' && trimmed.IndexOf('`', length) >= 0)
            return (default, 0);
        return (marker, length);
    }
}
