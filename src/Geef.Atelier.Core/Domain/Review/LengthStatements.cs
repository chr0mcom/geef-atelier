using System.Text.RegularExpressions;
using Geef.Atelier.Core.Domain.Checks;
using Geef.Atelier.Core.Domain.Writing;

namespace Geef.Atelier.Core.Domain.Review;

/// <summary>
/// Recognises a criterion that only says how long the whole text is, in German or English. When code checks that length, such a
/// criterion repeats the check: no reviewer can judge it better, and one that is told to leave lengths to code leaves it unjudged.
/// Deliberately narrow: a statement that names anything besides the length (a part of the text, a content, a tone) is kept, and so is
/// one with a number the checked length does not have.
/// </summary>
internal static partial class LengthStatements
{
    private static readonly HashSet<string> FillerWords = new(StringComparer.Ordinal)
    {
        "der", "die", "das", "den", "dem", "des", "ein", "eine", "einer", "einen", "einem", "eines", "ist", "sind", "sein", "soll",
        "sollte", "sollen", "darf", "dürfen", "muss", "müssen", "hat", "haben", "wird", "umfasst", "umfassen", "dauert", "dauern",
        "lang", "lange", "langen", "länger", "kurz", "etwa", "ungefähr", "circa", "ca", "rund", "zirka", "höchstens", "maximal", "max",
        "mindestens", "minimal", "genau", "exakt", "nicht", "mehr", "weniger", "als", "bis", "zu", "zwischen", "und", "oder", "von",
        "mit", "in", "im", "für", "auf", "bei", "beim", "um", "insgesamt", "gesamt", "gesamte", "gesamten", "ganze", "ganzen",
        "ganz", "nur", "sich", "auch", "es", "er", "sie", "text", "texte", "rede", "redebeitrag", "beitrag", "artikel", "brief",
        "mail", "e", "email", "nachricht", "schreiben", "vortrag", "ansprache", "grußwort", "gesprochen", "gesprochene",
        "gesprochenen", "sprechen", "vorgetragen", "vorlesen", "vorzulesen", "gelesen", "halten", "gehalten", "passen", "passt",
        "ausgelegt", "bemessen", "entspricht", "entsprechen", "überschreitet", "überschreiten", "unterschreitet", "unterschreiten",
        "braucht", "benötigt", "liegt", "liegen", "beträgt", "betragen", "bleibt", "bleiben", "zeit", "rahmen", "vorgabe", "vorgegebene",
        "vorgegebenen",
        "vorgelesen", "vortragen", "lässt", "lassen", "kann", "man", "füllt", "füllen", "reicht", "reichen", "geschrieben", "vorgesehen",
        "geplant", "angelegt", "normal", "normalem", "normalen", "normaler", "tempo", "sprechtempo", "redetempo", "lesetempo",
        "the", "a", "an", "of", "is", "are", "be", "must", "should", "may", "shall", "has", "have", "contains", "contain", "lasts",
        "last", "takes", "take", "long", "short", "about", "around", "roughly", "approximately", "approx", "at", "most", "least", "no",
        "not", "more", "less", "fewer", "than", "up", "to", "between", "and", "or", "with", "for", "on", "when", "read", "aloud",
        "spoken", "speak", "speaking", "delivered", "deliver", "speech", "article", "letter", "message", "piece", "talk", "address",
        "it", "its", "total", "overall", "whole", "entire", "only", "fit", "fits", "within", "exceed", "exceeds", "does", "do",
        "will", "would", "can", "time", "run", "runs", "keep", "kept", "stay", "stays", "limit", "limited", "given", "asked",
        "read", "reading", "out", "loud", "normal", "pace", "speed", "rate", "written", "meant", "designed", "planned", "last", "lasting",
    };

    private static readonly Dictionary<string, int> NumberWords = new(StringComparer.Ordinal)
    {
        ["eins"] = 1, ["zwei"] = 2, ["drei"] = 3, ["vier"] = 4, ["fünf"] = 5, ["sechs"] = 6, ["sieben"] = 7, ["acht"] = 8,
        ["neun"] = 9, ["zehn"] = 10, ["elf"] = 11, ["zwölf"] = 12, ["fünfzehn"] = 15, ["zwanzig"] = 20, ["dreißig"] = 30,
        ["one"] = 1, ["two"] = 2, ["three"] = 3, ["four"] = 4, ["five"] = 5, ["six"] = 6, ["seven"] = 7, ["eight"] = 8,
        ["nine"] = 9, ["ten"] = 10, ["eleven"] = 11, ["twelve"] = 12, ["fifteen"] = 15, ["twenty"] = 20, ["thirty"] = 30,
    };

    [GeneratedRegex(@"^(?:wort|wörter|wörtern|worte|worten|wortzahl|wortanzahl|zeichen|zeichenzahl|seiten?|minuten?|min|sekunden|words?|characters?|chars|pages?|minutes?|seconds?|\p{L}*minütig\p{L}*|\p{L}*seitig\p{L}*)$",
        RegexOptions.CultureInvariant)]
    private static partial Regex UnitWord();

    [GeneratedRegex(@"^(?:länge|gesamtlänge|textlänge|redelänge|dauer|sprechdauer|redezeit|sprechzeit|vortragszeit|lesezeit|umfang|length|duration)$",
        RegexOptions.CultureInvariant)]
    private static partial Regex LengthNoun();

    [GeneratedRegex(@"\d+(?:[.,]\d{3})*|\p{L}+", RegexOptions.CultureInvariant)]
    private static partial Regex Token();

    /// <summary>
    /// True when the criterion with this requirement and quote only states the length of the whole text that code checks with
    /// <paramref name="checkedLength"/>: its requirement says nothing else, and its quote of the request, if it has one, says nothing
    /// else either or is part of the passage the checked length was read from.
    /// </summary>
    public static bool RepeatsCheckedLength(string requirement, string? quote, LengthConstraint checkedLength)
    {
        var numbers = NumbersOf(checkedLength);
        if (!IsOnlyAbout(requirement, numbers))
            return false;
        return quote is null || IsOnlyAbout(quote, numbers) || Overlaps(quote, checkedLength.Quote);
    }

    /// <summary>True when <paramref name="instruction"/> says nothing but the length <paramref name="checkedLength"/> of the text.</summary>
    public static bool IsOnlyThisLength(string instruction, LengthConstraint checkedLength) =>
        IsOnlyAbout(instruction, NumbersOf(checkedLength));

    private static bool IsOnlyAbout(string statement, HashSet<long> numbers)
    {
        var measures = false;
        foreach (Match match in Token().Matches(statement.ToLowerInvariant()))
        {
            var token = match.Value;
            if (char.IsAsciiDigit(token[0]))
            {
                if (!long.TryParse(token.Replace(".", string.Empty).Replace(",", string.Empty), out var number) || !numbers.Contains(number))
                    return false;
            }
            else if (NumberWords.TryGetValue(token, out var word))
            {
                if (!numbers.Contains(word))
                    return false;
            }
            else if (UnitWord().IsMatch(token) || LengthNoun().IsMatch(token))
            {
                measures = true;
            }
            else if (!FillerWords.Contains(token))
            {
                return false;
            }
        }
        return measures;
    }

    private static HashSet<long> NumbersOf(LengthConstraint length)
    {
        var numbers = new HashSet<long>();
        if (length.Min is { } min)
            numbers.Add(min);
        if (length.Max is { } max)
            numbers.Add(max);
        foreach (Match match in Token().Matches(length.Quote.ToLowerInvariant()))
        {
            if (char.IsAsciiDigit(match.Value[0]))
            {
                if (long.TryParse(match.Value.Replace(".", string.Empty).Replace(",", string.Empty), out var number))
                    numbers.Add(number);
            }
            else if (NumberWords.TryGetValue(match.Value, out var word))
            {
                numbers.Add(word);
            }
        }
        return numbers;
    }

    private static bool Overlaps(string quote, string lengthQuote)
    {
        var left = QuoteVerifier.Normalize(quote).Trim().TrimEnd('.', '!', '?');
        var right = QuoteVerifier.Normalize(lengthQuote).Trim().TrimEnd('.', '!', '?');
        return left.Length > 0 && right.Length > 0
            && (QuoteVerifier.ContainsWholeWords(right, left) || QuoteVerifier.ContainsWholeWords(left, right));
    }
}
