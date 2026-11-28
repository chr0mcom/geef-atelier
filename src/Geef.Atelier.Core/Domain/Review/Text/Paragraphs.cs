using Geef.Atelier.Core.Domain.Writing;

namespace Geef.Atelier.Core.Domain.Review;

/// <summary>A paragraph of a text with its position, split as <see cref="ParagraphDiff"/> splits.</summary>
internal sealed record TextParagraph(int Start, int End, string Text);

/// <summary>Paragraphs of a text and which of them a new version changed.</summary>
internal static class Paragraphs
{
    /// <summary>The paragraphs of <paramref name="text"/> with their positions.</summary>
    public static IReadOnlyList<TextParagraph> Of(string text)
    {
        var result = new List<TextParagraph>();
        var position = 0;
        var unix = -2;
        var windows = -2;
        while (position < text.Length)
        {
            if (unix != -1 && unix < position)
                unix = text.IndexOf("\n\n", position, StringComparison.Ordinal);
            if (windows != -1 && windows < position)
                windows = text.IndexOf("\r\n\r\n", position, StringComparison.Ordinal);
            int end;
            int next;
            if (windows >= 0 && (unix < 0 || windows < unix))
                (end, next) = (windows, windows + 4);
            else if (unix >= 0)
                (end, next) = (unix, unix + 2);
            else
                (end, next) = (text.Length, text.Length);

            var from = position;
            var to = end;
            while (from < to && char.IsWhiteSpace(text[from]))
                from++;
            while (to > from && char.IsWhiteSpace(text[to - 1]))
                to--;
            if (to > from)
                result.Add(new TextParagraph(from, to, text[from..to]));
            position = next;
        }
        return result;
    }

    /// <summary>
    /// For every paragraph of <paramref name="revised"/> whether it is new or reworded compared with <paramref name="original"/>: an
    /// <see cref="ParagraphDiff.Op.Insert"/> block whose wording stands nowhere in the original. A paragraph that only moved is not
    /// changed.
    /// </summary>
    public static bool[] Changed(string original, string revised)
    {
        var known = Of(original).Select(p => p.Text).ToHashSet(StringComparer.Ordinal);
        return [.. Of(revised).Select(p => !known.Contains(p.Text))];
    }
}
