using System.Text.RegularExpressions;

namespace Geef.Atelier.Core.Domain.Review.Style;

/// <summary>A quotation of a text: in double quotes within one paragraph, or a block quote.</summary>
internal sealed record Quotation(string Inner, bool Block, bool SpeechIntroduced);

/// <summary>Finds quotations in double quotes and block quotes.</summary>
internal static partial class Quotations
{
    private const int ContextChars = 80;
    private const int TimeoutMilliseconds = 250;
    private const string Verbs =
        "sagt|sagte|sagten|erklärt|erklärte|erklärten|betont|betonte|schreibt|schrieb|meint|meinte|berichtet|berichtete|fragt|fragte|antwortet|antwortete|so|laut|said|says|told|wrote|writes|explained|added|noted|asked|according to";

    [GeneratedRegex(@"(?::|(?<!\p{L})(?:" + Verbs + @")(?!\p{L})[^.!?:;]{0,40}?)\s*$", RegexOptions.CultureInvariant, TimeoutMilliseconds)]
    private static partial Regex IntroductionBefore();

    [GeneratedRegex(@"^\s*[,–—-]?\s*(?:(?:sagt|sagte|erklärt|erklärte|betont|betonte|schreibt|schrieb|meint|meinte|berichtet|berichtete|said|says|wrote|explained|added|noted)(?!\p{L})|so\s+\p{Lu})", RegexOptions.CultureInvariant, TimeoutMilliseconds)]
    private static partial Regex IntroductionAfter();

    public static IReadOnlyList<Quotation> Of(string text)
    {
        var quotations = new List<Quotation>();
        var block = new List<string>();
        var paragraph = new List<string>();
        foreach (var line in MarkdownBlocks.Lines(text))
        {
            var trimmed = line.Text.TrimStart();
            if (!line.InCode && trimmed.StartsWith('>'))
            {
                block.Add(trimmed.TrimStart('>', ' ', '\t'));
                Flush(paragraph, quotations);
                continue;
            }
            FlushBlock(block, quotations);
            if (line.InCode || trimmed.Length == 0)
                Flush(paragraph, quotations);
            else
                paragraph.Add(line.Text);
        }
        FlushBlock(block, quotations);
        Flush(paragraph, quotations);
        return quotations;
    }

    private static void FlushBlock(List<string> block, List<Quotation> quotations)
    {
        foreach (var part in string.Join('\n', block).Split("\n\n", StringSplitOptions.RemoveEmptyEntries))
        {
            if (part.Any(char.IsLetterOrDigit))
                quotations.Add(new Quotation(part.Trim(), true, false));
        }
        block.Clear();
    }

    private static void Flush(List<string> paragraph, List<Quotation> quotations)
    {
        if (paragraph.Count == 0)
            return;
        Scan(string.Join(' ', paragraph), quotations);
        paragraph.Clear();
    }

    private static void Scan(string text, List<Quotation> quotations)
    {
        var open = -1;
        var closers = string.Empty;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (open >= 0)
            {
                if (closers.Contains(c) && (c != '"' || Closes(text, i)))
                {
                    Add(text, open, i, quotations);
                    open = -1;
                }
                continue;
            }
            closers = c switch
            {
                '„' => "“”\"",
                '“' => "”\"",
                '«' => "»",
                '»' => "«",
                '"' when Opens(text, i) => "\"",
                _ => string.Empty,
            };
            if (closers.Length > 0)
                open = i;
        }
    }

    private static bool Opens(string text, int index) =>
        (index == 0 || char.IsWhiteSpace(text[index - 1]) || text[index - 1] is '(' or '[' or '–' or '—' or '-' or ':' or '*' or '_')
        && index + 1 < text.Length && !char.IsWhiteSpace(text[index + 1]);

    private static bool Closes(string text, int index) =>
        index > 0 && !char.IsWhiteSpace(text[index - 1]) && (index + 1 >= text.Length || !char.IsLetterOrDigit(text[index + 1]));

    private static void Add(string text, int open, int close, List<Quotation> quotations)
    {
        var inner = text[(open + 1)..close].Trim();
        if (!inner.Any(char.IsLetterOrDigit))
            return;
        var from = Math.Max(0, open - ContextChars);
        var after = text.Substring(close + 1, Math.Min(ContextChars, text.Length - close - 1));
        var introduced = IntroductionBefore().IsMatch(text[from..open]) || IntroductionAfter().IsMatch(after);
        quotations.Add(new Quotation(inner, false, introduced));
    }
}
