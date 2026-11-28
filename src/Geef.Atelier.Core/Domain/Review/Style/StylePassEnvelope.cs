using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Geef.Atelier.Core.Domain.Checks;

namespace Geef.Atelier.Core.Domain.Review.Style;

/// <summary>The request and answer format of the style editor model.</summary>
public static partial class StylePassEnvelope
{
    /// <summary>First line of the conditions block.</summary>
    public const string ConditionsLead =
        "Diese Auflagen gelten zusätzlich zu Abschnitt 6 und gehen den Abschnitten 2 bis 5 vor. Sie sind Vorgaben des Auftraggebers oder Ergebnisse einer Prüfung und gehören nicht zum Text.";

    /// <summary>Condition when the headings are fixed.</summary>
    public const string HeadingsLine = "- Alle Überschriften bleiben wörtlich und in ihrer Reihenfolge.";

    /// <summary>Condition for a text that is not German.</summary>
    public const string NotGermanLine =
        "- Der Text ist nicht deutsch. Der Block „Lehnübersetzungen und Typografie“ aus Abschnitt 4 gilt nicht; Anführungszeichen, Gedankenstriche und die Großschreibung in Überschriften bleiben wie im Original.";

    /// <summary>Condition for a text that was already edited, without a list of new passages.</summary>
    public const string AlreadyEditedLine =
        "- Der Text wurde bereits lektoriert. Ändere nur, was eindeutig ein Muster nach Abschnitt 4 ist. Jeder andere Satz bleibt wörtlich.";

    /// <summary>First line of the condition for a text that was already edited, followed by the new passages.</summary>
    public const string AlreadyEditedPassagesLead =
        "- Der Text wurde bereits lektoriert. Neu sind nur diese Passagen; sie bearbeitest du vollständig:";

    /// <summary>Last line of the condition for a text that was already edited with new passages.</summary>
    public const string AlreadyEditedPassagesTail =
        "  In allen anderen Passagen änderst du nur, was eindeutig ein Muster nach Abschnitt 4 ist. Jeder andere Satz bleibt wörtlich.";

    /// <summary>Condition for one piece of a split text.</summary>
    public const string ExcerptLine =
        "- Dieses Stück ist ein Ausschnitt eines längeren Textes. Sein erster Absatz ist kein Auftakt, sein letzter kein Schluss.";

    /// <summary>First line of the condition for passages that stay word for word or go entirely.</summary>
    public const string KeepOrDropLead = "- Diese Passagen bleiben wörtlich oder entfallen ganz; sie werden nicht umformuliert:";

    /// <summary>Longest new passage quoted in the condition for an already edited text.</summary>
    public const int MaxNewPassageChars = 200;

    private const string Separator = "---";
    private const string ClassificationPrefix = "Einordnung:";
    private const string FindingsPrefix = "Befund:";

    [GeneratedRegex(@"<(?=/?(?:textsorte|text|befund|auflagen)\s*/?>)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex TagStart();

    [GeneratedRegex(@"‹(?=/?(?:textsorte|text|befund|auflagen)\s*/?>)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DefusedTagStart();

    [GeneratedRegex(@"</?text\s*>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RawTextTag();

    /// <summary>
    /// Splits the prompt file into the system message, up to and including the last line <c>---</c> before the placeholders, and the
    /// template of the data block after it.
    /// </summary>
    public static (string System, string DataTemplate) SplitPrompt(string promptFile)
    {
        ArgumentNullException.ThrowIfNull(promptFile);
        var position = promptFile.Length;
        while (position > 0)
        {
            var at = promptFile.LastIndexOf("<textsorte>", position - 1, StringComparison.Ordinal);
            if (at < 0)
                break;
            var head = promptFile[..at].TrimEnd();
            if (head.EndsWith('\n' + Separator, StringComparison.Ordinal))
                return (head, promptFile[at..]);
            position = at;
        }
        throw new FormatException("The prompt file has no line --- before the data block.");
    }

    /// <summary>The data block (user message) for <paramref name="text"/>.</summary>
    public static string BuildData(string text, string? textsorte, StyleConstraints constraints)
    {
        var data = new StringBuilder();
        data.Append("<textsorte>").Append(Defuse(OneLine(textsorte))).Append("</textsorte>\n");
        data.Append("<befund></befund>\n");
        var conditions = Auflagen(constraints);
        if (conditions.Length > 0)
            data.Append("<auflagen>\n").Append(conditions).Append("\n</auflagen>\n");
        data.Append("\n<text>\n").Append(Defuse(text)).Append("\n</text>");
        return data.ToString();
    }

    /// <summary>The condition lines; empty when there is no condition.</summary>
    public static string Auflagen(StyleConstraints constraints)
    {
        ArgumentNullException.ThrowIfNull(constraints);
        var lines = new List<string>();

        if (LengthLine(constraints) is { } length)
            lines.Add(length);
        var terms = constraints.RequiredTerms.Select(Safe).Where(t => t.Length > 0).Distinct(StringComparer.Ordinal).ToList();
        if (terms.Count > 0)
            lines.Add($"- Diese Wörter oder Wendungen bleiben im Text: {string.Join(", ", terms.Select(t => $"„{t}“"))}.");
        var protectedPassages = constraints.KeepOrDrop.Select(Safe).Where(p => p.Length > 0).Distinct(StringComparer.Ordinal).ToList();
        if (protectedPassages.Count > 0)
        {
            lines.Add(KeepOrDropLead);
            lines.AddRange(protectedPassages.Select(p => $"  „{p}“"));
        }
        if (constraints.StructureFixed)
            lines.Add(HeadingsLine);
        if (constraints.NotGerman)
            lines.Add(NotGermanLine);
        if (constraints.AlreadyEdited)
        {
            var passages = constraints.NewPassages.Select(Safe).Where(p => p.Length > 0).Select(Shorten).ToList();
            if (passages.Count == 0)
            {
                lines.Add(AlreadyEditedLine);
            }
            else
            {
                lines.Add(AlreadyEditedPassagesLead);
                lines.AddRange(passages.Select(p => $"  „{p}“"));
                lines.Add(AlreadyEditedPassagesTail);
            }
        }
        if (constraints.Excerpt)
            lines.Add(ExcerptLine);
        lines.AddRange(constraints.RetryLines.Select(Safe).Where(l => l.Length > 0)
            .Select(l => l.StartsWith("- ", StringComparison.Ordinal) ? l : "- " + l)
            .Distinct(StringComparer.Ordinal));

        return lines.Count == 0 ? string.Empty : ConditionsLead + "\n" + string.Join('\n', lines);
    }

    /// <summary>Reads the answer of the model about <paramref name="original"/>.</summary>
    public static StyleAnswer Parse(string? response, string original)
    {
        var unreadable = new StyleAnswer(false, null, null);
        if (string.IsNullOrWhiteSpace(response))
            return unreadable;

        var lines = response.ReplaceLineEndings("\n").Split('\n');
        var first = NextContentLine(lines, 0);
        if (first < 0 || !lines[first].Trim().StartsWith(ClassificationPrefix, StringComparison.Ordinal))
            return unreadable;
        var separator = NextContentLine(lines, first + 1);
        if (separator < 0 || lines[separator].Trim() != Separator)
            return unreadable;

        var start = NextContentLine(lines, separator + 1);
        if (start < 0)
            return unreadable;
        var end = lines.Length - 1;
        while (lines[end].Trim().Length == 0)
            end--;
        var text = string.Join('\n', lines[start..(end + 1)]);

        if (RepeatsEnvelope(text, original, ClassificationPrefix) || RepeatsEnvelope(text, original, FindingsPrefix) || RawTextTag().IsMatch(text))
            return unreadable;

        return new StyleAnswer(true, lines[first].Trim(), Restore(text));
    }

    /// <summary>Defuses the marks of the request format in <paramref name="text"/>.</summary>
    public static string Defuse(string text) => TagStart().Replace(text ?? string.Empty, "‹");

    /// <summary>Undoes <see cref="Defuse"/>.</summary>
    public static string Restore(string text) => DefusedTagStart().Replace(text ?? string.Empty, "<");

    private static string? LengthLine(StyleConstraints constraints)
    {
        if (constraints.Length is not { } length)
            return null;
        var (low, high) = DraftCheckEvaluator.AcceptedBounds(length);
        if (low is null && high is null)
            return null;
        var unit = length.Unit == LengthUnit.Words ? "Wörter" : "Zeichen";
        var bounds = (low, high) switch
        {
            ({ } min, { } max) => $"mindestens {Number(min)} und höchstens {Number(max)}",
            ({ } min, null) => $"mindestens {Number(min)}",
            (null, { } max) => $"höchstens {Number(max)}",
            _ => string.Empty,
        };
        return $"- Länge: Der Text hat jetzt {Number(constraints.CurrentCount)} {unit}. Der überarbeitete Text hat {bounds}.";
    }

    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);

    private static bool RepeatsEnvelope(string text, string original, string prefix) =>
        StartsWith(text, prefix) && !StartsWith(original, prefix);

    private static bool StartsWith(string text, string prefix) =>
        (text ?? string.Empty).TrimStart().TrimStart('#', '*', '_', '>', ' ').StartsWith(prefix, StringComparison.Ordinal);

    private static int NextContentLine(string[] lines, int from)
    {
        for (var i = from; i < lines.Length; i++)
        {
            if (lines[i].Trim().Length > 0)
                return i;
        }
        return -1;
    }

    private static string Safe(string? value) => Defuse(OneLine(value));

    private static string Shorten(string value) =>
        value.Length <= MaxNewPassageChars ? value : value[..(MaxNewPassageChars - 1)].TrimEnd() + "…";

    private static string OneLine(string? value) =>
        string.Join(' ', (value ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
}
