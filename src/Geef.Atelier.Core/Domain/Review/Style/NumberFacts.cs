using System.Globalization;
using System.Text.RegularExpressions;

namespace Geef.Atelier.Core.Domain.Review.Style;

/// <summary>
/// A figure, a date or the name of a month or weekday in a text. <see cref="Required"/> is false for readings that are too uncertain
/// to be missed (such as the English word <c>one</c>); they still count as being there.
/// </summary>
internal sealed record TextFact(string Key, string Display, bool Required);

/// <summary>
/// Reads figures by value (digits, thousands separators, number words up to twelve, ordinals before a period), dates (written with
/// dots, as ISO or with the month's name) and times, and separately the names of months and weekdays outside dates.
/// </summary>
internal static partial class NumberFacts
{
    private const RegexOptions Options = RegexOptions.CultureInvariant | RegexOptions.IgnoreCase;
    private const int TimeoutMilliseconds = 250;
    private const string MonthNames =
        "Januar|Jänner|Jan|Februar|Feber|Feb|März|Mär|Mrz|April|Apr|Mai|Juni|Jun|Juli|Jul|August|Aug|September|Sept|Sep|Oktober|Okt|November|Nov|Dezember|Dez|" +
        "January|February|March|Mar|May|June|July|October|Oct|December|Dec";

    private static readonly Dictionary<string, int> Months = new(StringComparer.OrdinalIgnoreCase)
    {
        ["januar"] = 1, ["jänner"] = 1, ["jan"] = 1, ["january"] = 1, ["februar"] = 2, ["feber"] = 2, ["feb"] = 2, ["february"] = 2,
        ["märz"] = 3, ["mär"] = 3, ["mrz"] = 3, ["march"] = 3, ["mar"] = 3, ["april"] = 4, ["apr"] = 4, ["mai"] = 5, ["may"] = 5,
        ["juni"] = 6, ["jun"] = 6, ["june"] = 6, ["juli"] = 7, ["jul"] = 7, ["july"] = 7, ["august"] = 8, ["aug"] = 8,
        ["september"] = 9, ["sept"] = 9, ["sep"] = 9, ["oktober"] = 10, ["okt"] = 10, ["october"] = 10, ["oct"] = 10,
        ["november"] = 11, ["nov"] = 11, ["dezember"] = 12, ["dez"] = 12, ["december"] = 12, ["dec"] = 12,
    };

    private static readonly Dictionary<string, int> NumberWords = new(StringComparer.OrdinalIgnoreCase)
    {
        ["null"] = 0, ["eins"] = 1, ["zwei"] = 2, ["zweier"] = 2, ["zweien"] = 2, ["zwo"] = 2, ["drei"] = 3, ["dreier"] = 3,
        ["dreien"] = 3, ["vier"] = 4, ["fünf"] = 5, ["sechs"] = 6, ["sieben"] = 7, ["acht"] = 8, ["neun"] = 9, ["zehn"] = 10,
        ["elf"] = 11, ["zwölf"] = 12, ["zero"] = 0, ["one"] = 1, ["two"] = 2, ["three"] = 3, ["four"] = 4, ["five"] = 5, ["six"] = 6,
        ["seven"] = 7, ["eight"] = 8, ["nine"] = 9, ["ten"] = 10, ["eleven"] = 11, ["twelve"] = 12,
    };

    private static readonly Dictionary<string, int> OrdinalStems = new(StringComparer.OrdinalIgnoreCase)
    {
        ["erst"] = 1, ["zweit"] = 2, ["dritt"] = 3, ["viert"] = 4, ["fünft"] = 5, ["sechst"] = 6, ["siebt"] = 7, ["siebent"] = 7,
        ["acht"] = 8, ["neunt"] = 9, ["zehnt"] = 10, ["elft"] = 11, ["zwölft"] = 12,
    };

    private static readonly Dictionary<string, int> EnglishOrdinals = new(StringComparer.OrdinalIgnoreCase)
    {
        ["first"] = 1, ["second"] = 2, ["third"] = 3, ["fourth"] = 4, ["fifth"] = 5, ["sixth"] = 6, ["seventh"] = 7, ["eighth"] = 8,
        ["ninth"] = 9, ["tenth"] = 10, ["eleventh"] = 11, ["twelfth"] = 12,
    };

    private static readonly string[] Weekdays =
        ["montag", "dienstag", "mittwoch", "donnerstag", "freitag", "samstag", "sonntag"];

    private static readonly string[] EnglishWeekdays =
        ["monday", "tuesday", "wednesday", "thursday", "friday", "saturday", "sunday"];

    [GeneratedRegex(@"(?<![\d.\-])(\d{4})-(\d{2})-(\d{2})(?![\d\-])", Options, TimeoutMilliseconds)]
    private static partial Regex IsoDate();

    [GeneratedRegex(@"(?<![\d.,])(\d{1,2})\.[ \u00a0]?(\d{1,2})\.(?:[ \u00a0]?(\d{4}|\d{2}))?(?![\d])", Options, TimeoutMilliseconds)]
    private static partial Regex DottedDate();

    [GeneratedRegex(@"(?<![\d.,])(\d{1,2})(?:\.|st|nd|rd|th)?[\s\u00a0]*(?:of\s+)?(?-i:(" + MonthNames + @"))(?!\p{L})\.?(?:[\s\u00a0]+(\d{4})(?!\d))?", Options, TimeoutMilliseconds)]
    private static partial Regex DayMonthDate();

    [GeneratedRegex(@"(?<!\p{L})(January|February|March|April|May|June|July|August|September|October|November|December|Jan|Feb|Mar|Apr|Jun|Jul|Aug|Sept|Sep|Oct|Nov|Dec)\.?[\s\u00a0]+(\d{1,2})(?:st|nd|rd|th)?(?![\d\p{L}:]|[.,]\d)(?:,?[\s\u00a0]+(\d{4})(?!\d))?", RegexOptions.CultureInvariant, TimeoutMilliseconds)]
    private static partial Regex MonthDayDate();

    [GeneratedRegex(@"(?<![\d:.,])([01]?\d|2[0-4]):([0-5]\d)(?![\d:])(?:[\s\u00a0]*Uhr)?", Options, TimeoutMilliseconds)]
    private static partial Regex ClockTime();

    [GeneratedRegex(@"(?<![\d:.,])([01]?\d|2[0-4])\.([0-5]\d)[\s\u00a0]*Uhr", Options, TimeoutMilliseconds)]
    private static partial Regex DottedTime();

    [GeneratedRegex(@"(?<![\d:.,])([01]?\d|2[0-4])[\s\u00a0]*Uhr(?:[\s\u00a0]+([0-5]\d)(?![\d.,]))?", Options, TimeoutMilliseconds)]
    private static partial Regex HourTime();

    [GeneratedRegex(@"(?<![\d.,])\d{1,3}(?:(?:\.\d{3})+|(?:,\d{3})+|(?:['’]\d{3})+|(?:[ \u00a0\u202f\u2009]\d{3})+)(?!\d)(?:[.,]\d{1,2}(?!\d|[.,]\d))?", Options, TimeoutMilliseconds)]
    private static partial Regex Grouped();

    [GeneratedRegex(@"\d+(?:[.,]\d+)*", Options, TimeoutMilliseconds)]
    private static partial Regex Digits();

    [GeneratedRegex(@"(?<!\p{L})(?:beide|beides|beiden|beider|beidem|both)(?!\p{L})", Options, TimeoutMilliseconds)]
    private static partial Regex BothWord();

    [GeneratedRegex(@"(?<![\p{L}\p{N}])(null|eins|zweier|zweien|zwei|zwo|dreier|dreien|drei|vier|fünf|sechs|sieben|acht|neun|zehn|elf|zwölf|zero|one|two|three|four|five|six|seven|eight|nine|ten|eleven|twelve)(?=$|[^\p{L}\p{N}]|-?(?:jährig|stündig|tägig|wöchig|monatig|minütig|köpfig|seitig|stufig|teilig|spurig|fach|mal(?!\p{L})))", Options, TimeoutMilliseconds)]
    private static partial Regex NumberWord();

    [GeneratedRegex(@"(?<!\p{L})(erst|zweit|dritt|viert|fünft|sechst|siebent|siebt|acht|neunt|zehnt|elft|zwölft)(?:e|er|es|en|em)(?!\p{L})([\s\u00a0]+(?:Quartal\p{L}*|Halbjahr\p{L}*))?", Options, TimeoutMilliseconds)]
    private static partial Regex OrdinalWord();

    [GeneratedRegex(@"(?<!\p{L})(first|second|third|fourth|fifth|sixth|seventh|eighth|ninth|tenth|eleventh|twelfth)(?!\p{L})([\s\u00a0]+(?:quarter|half)(?!\p{L}))?", Options, TimeoutMilliseconds)]
    private static partial Regex EnglishOrdinalWord();

    [GeneratedRegex(@"(?<!\p{L})(?:(Januar|Jänner|Februar|März|April|Mai|Juni|Juli|August|September|Oktober|November|Dezember|January|February|March|May|June|July|October|December)(?:s)?(?!\p{L})|(Montag|Dienstag|Mittwoch|Donnerstag|Freitag|Samstag|Sonnabend|Sonntag)(?:s|es|e|en)?(?=$|\P{L}|morgen|vormittag|mittag|nachmittag|abend|nacht)|(Monday|Tuesday|Wednesday|Thursday|Friday|Saturday|Sunday)(?:s)?(?!\p{L}))", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase, TimeoutMilliseconds)]
    private static partial Regex CalendarWord();

    /// <summary>The figures and dates of <paramref name="text"/>, and the text with the dates taken out.</summary>
    public static IReadOnlyList<TextFact> Figures(string text)
    {
        var facts = new List<TextFact>();
        var rest = TakeDates(text, facts);

        rest = Take(rest, ClockTime(), facts, m => Time(m.Groups[1].Value, m.Groups[2].Value, m, rest));
        rest = Take(rest, DottedTime(), facts, m => Time(m.Groups[1].Value, m.Groups[2].Value, m, rest));
        rest = Take(rest, HourTime(), facts, m => Time(m.Groups[1].Value, m.Groups[2].Success ? m.Groups[2].Value : "00", m, rest));
        rest = Take(rest, Grouped(), facts, m => [Number(Ungrouped(m.Value), Context(rest, m), true)]);
        rest = Take(rest, Digits(), facts, m => [Number(m.Value, Context(rest, m), true)]);

        foreach (Match match in OrdinalWord().Matches(rest))
            facts.Add(Value(OrdinalStems[match.Groups[1].Value], Context(rest, match), match.Groups[2].Success));
        foreach (Match match in EnglishOrdinalWord().Matches(rest))
            facts.Add(Value(EnglishOrdinals[match.Groups[1].Value], Context(rest, match), match.Groups[2].Success));
        foreach (Match match in BothWord().Matches(rest))
            facts.Add(Value(2, Context(rest, match), false));
        foreach (Match match in NumberWord().Matches(rest))
        {
            var word = match.Value;
            var required = !word.Equals("one", StringComparison.OrdinalIgnoreCase) && !IsIdiom(rest, match);
            facts.Add(Value(NumberWords[word], Context(rest, match), required));
        }

        return facts;
    }

    /// <summary>The names of months and weekdays outside dates, by their number, so that a translation or an inflection does not count.</summary>
    public static IReadOnlyList<TextFact> CalendarWords(string text)
    {
        var facts = new List<TextFact>();
        var rest = TakeDates(text, []);
        foreach (Match match in CalendarWord().Matches(rest))
        {
            if (match.Groups[1].Success)
            {
                var name = match.Groups[1].Value;
                if (!char.IsUpper(match.Value[0]))
                    continue;
                var ambiguous = name.Equals("May", StringComparison.Ordinal) || name.Equals("March", StringComparison.Ordinal);
                facts.Add(new TextFact($"month:{Months[name]}", match.Value, !ambiguous || !AtSentenceStart(rest, match.Index)));
            }
            else if (match.Groups[2].Success)
            {
                var name = match.Groups[2].Value.ToLowerInvariant();
                if (!char.IsUpper(match.Value[0]) && !match.Value.EndsWith('s'))
                    continue;
                var day = name == "sonnabend" ? 6 : Array.IndexOf(Weekdays, name) + 1;
                facts.Add(new TextFact($"weekday:{day}", match.Value, true));
            }
            else if (char.IsUpper(match.Value[0]))
            {
                var day = Array.IndexOf(EnglishWeekdays, match.Groups[3].Value.ToLowerInvariant()) + 1;
                facts.Add(new TextFact($"weekday:{day}", match.Value, true));
            }
        }
        return facts;
    }

    private static string TakeDates(string text, List<TextFact> facts)
    {
        var rest = Take(text, IsoDate(), facts, m => Date(m.Groups[1].Value, m.Groups[2].Value, m.Groups[3].Value, m.Value));
        rest = Take(rest, DottedDate(), facts, m => Date(m.Groups[3].Value, m.Groups[2].Value, m.Groups[1].Value, m.Value));
        rest = Take(rest, DayMonthDate(), facts, m => Date(m.Groups[3].Value, Month(m.Groups[2].Value), m.Groups[1].Value, m.Value));
        return Take(rest, MonthDayDate(), facts, m => Date(m.Groups[3].Value, Month(m.Groups[1].Value), m.Groups[2].Value, m.Value));
    }

    private static string Month(string name) => Months.TryGetValue(name, out var month) ? month.ToString(CultureInfo.InvariantCulture) : "0";

    private static IReadOnlyList<TextFact>? Date(string year, string month, string day, string display)
    {
        if (!int.TryParse(month, NumberStyles.None, CultureInfo.InvariantCulture, out var m) || m is < 1 or > 12
            || !int.TryParse(day, NumberStyles.None, CultureInfo.InvariantCulture, out var d) || d is < 1 or > 31)
            return null;
        var dayKey = $"{m:00}-{d:00}";
        var shown = display.Trim().TrimEnd('.', ',');
        if (!int.TryParse(year, NumberStyles.None, CultureInfo.InvariantCulture, out var y))
            return [new TextFact($"day:{dayKey}", shown, true)];
        if (year.Length == 2)
            y += 2000;
        return
        [
            new TextFact($"date:{y}-{dayKey}", shown, true),
            new TextFact($"day:{dayKey}", shown, false),
            new TextFact(Key(y), shown, false),
        ];
    }

    private static IReadOnlyList<TextFact> Time(string hour, string minute, Match match, string text)
    {
        var h = int.Parse(hour, CultureInfo.InvariantCulture);
        return minute == "00"
            ? [Value(h, Context(text, match), true)]
            : [new TextFact($"time:{h}:{minute}", match.Value.Trim(), true)];
    }

    private static string Ungrouped(string value)
    {
        var decimals = string.Empty;
        for (var length = 2; length <= 3 && length < value.Length; length++)
        {
            if (value[^length] is '.' or ',')
            {
                decimals = "." + value[^(length - 1)..];
                value = value[..^length];
                break;
            }
        }
        return new string([.. value.Where(char.IsDigit)]) + decimals;
    }

    private static TextFact Number(string raw, string display, bool required)
    {
        var parts = raw.Split(['.', ',']);
        if (parts.Length <= 2
            && decimal.TryParse(raw.Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value))
            return new TextFact("n:" + value.ToString("0.############################", CultureInfo.InvariantCulture), display, required);
        return new TextFact("n:" + string.Join('.', parts), display, required);
    }

    private static TextFact Value(int value, string display, bool required) => new(Key(value), display, required);

    private static string Key(int value) => "n:" + value.ToString(CultureInfo.InvariantCulture);

    private static string Take(string text, Regex pattern, List<TextFact> facts, Func<Match, IReadOnlyList<TextFact>?> read)
    {
        var matches = pattern.Matches(text);
        if (matches.Count == 0)
            return text;
        var rest = text.ToCharArray();
        foreach (Match match in matches)
        {
            if (read(match) is not { } found)
                continue;
            facts.AddRange(found);
            for (var i = match.Index; i < match.Index + match.Length; i++)
            {
                if (rest[i] != '\n')
                    rest[i] = '\u0001';
            }
        }
        return new string(rest);
    }

    private static string Context(string text, Match match)
    {
        var end = match.Index + match.Length;
        var position = end;
        while (position < text.Length && text[position] is ' ' or '\u00a0' or '-' or '%')
            position++;
        while (position < text.Length && position - end < 30 && char.IsLetter(text[position]))
            position++;
        return text[match.Index..position].Replace("\u0001", string.Empty).Trim();
    }

    private static bool IsIdiom(string text, Match match)
    {
        if (!match.Value.Equals("acht", StringComparison.OrdinalIgnoreCase))
            return false;
        var before = text[Math.Max(0, match.Index - 8)..match.Index].TrimEnd();
        return before.EndsWith("außer", StringComparison.OrdinalIgnoreCase) || before.EndsWith(" in", StringComparison.OrdinalIgnoreCase)
            || before.EndsWith("gib", StringComparison.OrdinalIgnoreCase);
    }

    private static bool AtSentenceStart(string text, int index)
    {
        var position = index - 1;
        while (position >= 0 && text[position] is ' ' or '\t' or '"' or '„' or '“' or '(' or '*' or '_' or '#' or '>' or '-')
            position--;
        return position < 0 || text[position] is '.' or '!' or '?' or ':' or '\n' or '\r';
    }
}
