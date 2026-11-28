using System.Globalization;
using System.Text.RegularExpressions;
using Geef.Atelier.Core.Configuration;
using Geef.Atelier.Core.Domain.Checks;
using Geef.Atelier.Core.Domain.FactCheck;
using Geef.Atelier.Core.Domain.Reports;
using Geef.Atelier.Core.Domain.Writing;

namespace Geef.Atelier.Core.Domain.Review;

/// <summary>
/// One criterion the text is checked against; <see cref="Source"/> is one of <see cref="CriterionSources"/>. <see cref="Forbids"/>
/// marks a criterion that only rules something out: only for such a criterion a verdict <c>met</c> counts without a passage of the text.
/// </summary>
public sealed record ReviewCriterion(string Id, CriterionKind Kind, string Requirement, string? Quote, string Source,
    bool Downgraded = false, bool Forbids = false);

/// <summary>
/// A word band derived from a length given in minutes, pages, words or characters, with the assumption behind it, such as
/// <c>at 110–150 words a minute</c>.
/// </summary>
public sealed record DerivedLength(LengthConstraint Band, string Assumption, string Quote)
{
    /// <summary>The band and the assumption as one phrase, such as <c>taken as 330–450 words at 110–150 words a minute</c>.</summary>
    public string Describe()
    {
        var unit = Band.Unit == LengthUnit.Words ? "words" : "characters";
        var range = (Band.Min, Band.Max) switch
        {
            ({ } min, { } max) when min == max => $"{Number(min)} {unit}",
            ({ } min, { } max) => $"{Number(min)}–{Number(max)} {unit}",
            ({ } min, null) => $"at least {Number(min)} {unit}",
            (null, { } max) => $"at most {Number(max)} {unit}",
            _ => unit,
        };
        return $"taken as {range} {Assumption}";
    }

    private static string Number(int value) => value.ToString("N0", CultureInfo.InvariantCulture);
}

/// <summary>The standard the text of a run is checked against; <see cref="Dropped"/> counts criteria left out by a cap or as repeats.</summary>
public sealed record ReviewRubric(string TextType, string? LektoratTextsorte, string Reader, string Purpose,
    IReadOnlyList<ReviewCriterion> Criteria, bool StructureFixed, DerivedLength? Length,
    IReadOnlyList<string> Risks, IReadOnlyList<string> Advice, RubricOrigin Origin, int Dropped = 0);

/// <summary>Turns the proposal of the strategy advisor into the rubric of a run.</summary>
public static partial class RubricRules
{
    /// <summary>Most proposed criteria whose quotes are looked up at all; the strategy advisor lists the ones asked for first.</summary>
    public const int MaxProposedCriteria = 30;

    /// <summary>Longest kind of text for the final style edit.</summary>
    public const int MaxTextsorteChars = 60;

    /// <summary>Most words of the kind of text for the final style edit.</summary>
    public const int MaxTextsorteWords = 6;

    /// <summary>Most criteria of a rubric as the strategy advisor proposes it.</summary>
    public const int MaxCriteria = 12;

    /// <summary>Most derived criteria among them.</summary>
    public const int MaxDerived = 4;

    /// <summary>Most risks kept.</summary>
    public const int MaxRisks = 3;

    /// <summary>Most points of advice kept.</summary>
    public const int MaxAdvice = 5;

    /// <summary>Requirement of the first criterion of a change run when the advisor gives none for the whole change.</summary>
    public const string ChangeRequirement = "The text makes the newest change the person asked for.";

    /// <summary>Requirement of the second criterion of a change run.</summary>
    public const string KeepRestRequirement = "Everything the change does not ask for stays as it is.";

    private const double ChangeCoverage = 0.6;
    private const int MaxExtraWords = 2;
    private const int MaxDerivedWords = 1_000_000;

    private static readonly HashSet<string> FillerWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "bitte", "please", "höchstens", "maximal", "max", "mindestens", "etwa", "circa", "ca", "rund", "genau", "nur", "und", "the",
        "a", "an", "at", "most", "least", "about", "only", "auf", "in", "mit", "der", "die", "das", "ein", "eine", "schreibe",
        "schreib", "write", "keine", "kein", "no", "ohne", "without", "be", "sein", "lang", "long",
    };

    [GeneratedRegex(@"\b(?:kein\p{L}*|nicht|nichts|nie|niemals|ohne|weder|vermeid\p{L}*|verzicht\p{L}*|no|not|never|without|avoid\p{L}*|don't|doesn't|omit\p{L}*)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ProhibitionPattern();

    [GeneratedRegex(@"\b(?:streich\p{L}*|entfern\p{L}*|lösch\p{L}*|weglass\p{L}*|weg|raus|remove\p{L}*|delete\p{L}*|drop|cut\s+out|take\s+out)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RemovalPattern();

    [GeneratedRegex(@"^\W*(?:(?:bitte|please|write|schreibe?|antworte|reply|the text|der text)\s+)?(?:(?:is|ist)\s+)?(?:(?:written|geschrieben|verfasst)\s+)?(?:in|auf)\s+(?:german|english|deutsch\p{L}*|englisch\p{L}*)(?:\s+(?:sprache|language|verfasst|geschrieben|schreiben|please|bitte))?\W*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex LanguageOnlyPattern();

    [GeneratedRegex(@"^[\p{L}\p{M} \-–/&(),]+$", RegexOptions.CultureInvariant)]
    private static partial Regex TextsorteCharacters();

    /// <summary>
    /// The kind of text for the final style edit, or <c>null</c> when it is not a short plain name. It is the one thing from the
    /// planning step that goes to the provider of the style edit, which never gets the request, the files or the profile, so anything
    /// long, with figures, addresses or other marks is dropped.
    /// </summary>
    internal static string? CleanTextsorte(string? value)
    {
        var line = OneLine(value);
        return line.Length is > 0 and <= MaxTextsorteChars
            && line.Split(' ').Length <= MaxTextsorteWords
            && TextsorteCharacters().IsMatch(line)
            && !line.Contains("//", StringComparison.Ordinal)
            && !line.Contains("www", StringComparison.OrdinalIgnoreCase)
                ? line
                : null;
    }

    /// <summary>
    /// True when the instruction rules something out (a negation or the removal of something), judged by its words; used only for
    /// criteria the code adds itself, where no model said so.
    /// </summary>
    internal static bool SoundsForbidding(string instruction) =>
        ProhibitionPattern().IsMatch(instruction) || RemovalPattern().IsMatch(instruction);

    /// <summary>Checks the proposal against the material and the rules code already checks.</summary>
    public static ReviewRubric Verify(ProposedRubric proposed, FactMaterial material, OrderConstraints constraints,
        string? revisionHint, ReviewOptions options)
    {
        ArgumentNullException.ThrowIfNull(proposed);
        ArgumentNullException.ThrowIfNull(material);
        ArgumentNullException.ThrowIfNull(constraints);
        ArgumentNullException.ThrowIfNull(options);

        var dropped = 0;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var explicitCriteria = new List<ReviewCriterion>();
        var derived = new List<ReviewCriterion>();
        var sources = PersonSources(material).ToList();

        var offered = proposed.Criteria ?? [];
        dropped += Math.Max(0, offered.Count - MaxProposedCriteria);
        foreach (var item in offered.Take(MaxProposedCriteria))
        {
            var requirement = OneLine(item?.Requirement);
            if (item is null || requirement.Length == 0 || !seen.Add(QuoteVerifier.Normalize(requirement)))
            {
                dropped++;
                continue;
            }

            var claimed = string.Equals(item.Kind?.Trim(), "explicit", StringComparison.OrdinalIgnoreCase);
            var quote = claimed ? FindQuote(sources, item.Quote) : null;
            var criterion = new ReviewCriterion(string.Empty, quote is null ? CriterionKind.Derived : CriterionKind.Explicit,
                requirement, quote, CriterionSources.Advisor, claimed && quote is null, item.Forbids);
            (quote is null ? derived : explicitCriteria).Add(criterion);
        }

        var change = OneLine(revisionHint);
        var fixedCriteria = new List<ReviewCriterion>();
        if (change.Length > 0)
        {
            var own = explicitCriteria.FirstOrDefault(c => CoversChange(change, c.Quote!));
            if (own is not null)
                explicitCriteria.Remove(own);
            fixedCriteria.Add(own ?? ChangeCriterion(revisionHint!));
            var keepRest = explicitCriteria.RemoveAll(c => SaysKeepRest(c.Requirement)) + derived.RemoveAll(c => SaysKeepRest(c.Requirement));
            dropped += Math.Max(0, keepRest - 1);
            fixedCriteria.Add(KeepRestCriterion());
        }

        dropped += explicitCriteria.RemoveAll(c => RepeatsRule(c.Quote, constraints));
        dropped += derived.RemoveAll(c => RepeatsRule(c.Requirement, constraints));
        var derivedLength = constraints.Length is null ? Derive(proposed.LengthHint, sources, options) : null;
        if ((constraints.Length ?? derivedLength?.Band) is { } checkedLength)
        {
            dropped += explicitCriteria.RemoveAll(c => LengthStatements.RepeatsCheckedLength(c.Requirement, c.Quote, checkedLength));
            dropped += derived.RemoveAll(c => LengthStatements.RepeatsCheckedLength(c.Requirement, c.Quote, checkedLength));
        }

        var room = MaxCriteria - fixedCriteria.Count;
        var takenExplicit = explicitCriteria.Take(room).ToList();
        var takenDerived = derived.Take(Math.Min(MaxDerived, room - takenExplicit.Count)).ToList();
        dropped += explicitCriteria.Count - takenExplicit.Count + derived.Count - takenDerived.Count;

        var criteria = fixedCriteria.Concat(takenExplicit).Concat(takenDerived)
            .Select((c, index) => c with { Id = $"C{index + 1}" })
            .ToList();

        return new ReviewRubric(OneLine(proposed.TextType), CleanTextsorte(proposed.LektoratTextsorte), OneLine(proposed.Reader),
            OneLine(proposed.Purpose), criteria, proposed.StructureFixed, derivedLength,
            Lines(proposed.Risks, MaxRisks), Lines(proposed.Advice, MaxAdvice), RubricOrigin.Advisor, dropped);
    }

    /// <summary>The rubric of a run whose strategy advisor failed.</summary>
    public static ReviewRubric Fallback(string? revisionHint)
    {
        IReadOnlyList<ReviewCriterion> criteria = string.IsNullOrWhiteSpace(revisionHint)
            ? []
            : [ChangeCriterion(revisionHint) with { Id = "C1" }, KeepRestCriterion() with { Id = "C2" }];
        return new ReviewRubric(string.Empty, null, string.Empty, string.Empty, criteria, false, null, [], [], RubricOrigin.Fallback);
    }

    /// <summary>
    /// The rubric of a report, for a run that only catches up the style edit and therefore works out none of its own: the edit gets
    /// the same text kind, structure and length, and the comparison the same points asked for. Without a rubric in the report it is
    /// <see cref="Fallback"/> without a change.
    /// </summary>
    public static ReviewRubric FromReport(ReportRubric? report)
    {
        if (report is null)
            return Fallback(null);
        var criteria = (report.Criteria ?? [])
            .Select(c => new ReviewCriterion(c.Id, c.Kind, c.Requirement, c.Quote,
                c.Quote is null && c.Requirement == KeepRestRequirement ? CriterionSources.Code : CriterionSources.Advisor, c.Downgraded,
                Forbids: c.Requirement == KeepRestRequirement))
            .ToList();
        return new ReviewRubric(report.TextType ?? string.Empty, CleanTextsorte(report.LektoratTextsorte), report.Reader ?? string.Empty,
            report.Purpose ?? string.Empty, criteria, report.StructureFixed, report.Length, report.Risks ?? [], report.Advice ?? [],
            report.Origin, report.Dropped);
    }

    /// <summary>True for the criterion the code sets so that a change run keeps everything else; it is judged by comparing the versions.</summary>
    internal static bool IsKeepRest(ReviewCriterion criterion) =>
        criterion.Source == CriterionSources.Code && criterion.Requirement == KeepRestRequirement;

    private static ReviewCriterion ChangeCriterion(string revisionHint) =>
        new(string.Empty, CriterionKind.Explicit, ChangeRequirement, revisionHint.Trim(), CriterionSources.Code,
            Forbids: SoundsForbidding(revisionHint));

    private static ReviewCriterion KeepRestCriterion() =>
        new(string.Empty, CriterionKind.Explicit, KeepRestRequirement, null, CriterionSources.Code, Forbids: true);

    private static bool CoversChange(string change, string quote)
    {
        var all = WordList(change);
        var part = WordList(quote);
        if (all.Count == 0 || part.Count < all.Count * ChangeCoverage)
            return false;
        return QuoteVerifier.ContainsWholeWords(change, quote.Trim().TrimEnd('.', '!', '?'));
    }

    private static bool SaysKeepRest(string requirement)
    {
        var text = requirement.ToLowerInvariant();
        var restOfText = text.Contains("does not ask for", StringComparison.Ordinal)
            || text.Contains("nicht verlangt", StringComparison.Ordinal)
            || text.Contains("not asked for", StringComparison.Ordinal);
        return restOfText && (text.Contains("stays", StringComparison.Ordinal) || text.Contains("unchanged", StringComparison.Ordinal)
            || text.Contains("bleib", StringComparison.Ordinal) || text.Contains("unverändert", StringComparison.Ordinal));
    }

    private static bool RepeatsRule(string? statement, OrderConstraints constraints)
    {
        if (string.IsNullOrWhiteSpace(statement))
            return false;
        if (constraints.Language is not null && LanguageOnlyPattern().IsMatch(statement))
            return true;

        var words = WordList(statement);
        foreach (var rule in RuleQuotes(constraints))
        {
            var ruleWords = WordList(rule);
            if (ruleWords.Count == 0 || words.Count == 0)
                continue;
            if (words.SequenceEqual(ruleWords, StringComparer.OrdinalIgnoreCase))
                return true;
            if (ContainsRun(words, ruleWords) && words.Count - ruleWords.Count <= MaxExtraWords
                && words.Except(ruleWords, StringComparer.OrdinalIgnoreCase).All(FillerWords.Contains))
                return true;
            if (words.Count >= 2 && words.Count * 2 >= ruleWords.Count && ContainsRun(ruleWords, words))
                return true;
        }
        return false;
    }

    private static IEnumerable<string> RuleQuotes(OrderConstraints constraints)
    {
        if (constraints.Length is { } length)
            yield return length.Quote;
        if (constraints.ForbidPlaceholders && constraints.ForbidPlaceholdersQuote is { } placeholders)
            yield return placeholders;
        foreach (var rule in constraints.ForbiddenPatterns)
            yield return rule.Quote;
        foreach (var rule in constraints.ForbiddenTerms.Concat(constraints.RequiredTerms))
            yield return rule.Quote;
    }

    private static bool ContainsRun(List<string> haystack, List<string> needle)
    {
        for (var start = 0; start + needle.Count <= haystack.Count; start++)
        {
            var offset = 0;
            while (offset < needle.Count && string.Equals(haystack[start + offset], needle[offset], StringComparison.OrdinalIgnoreCase))
                offset++;
            if (offset == needle.Count)
                return true;
        }
        return false;
    }

    private static List<string> WordList(string text) =>
        [.. QuoteVerifier.Normalize(text).Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(w => w.Trim('.', ',', ';', ':', '!', '?', '"', '\'', '(', ')'))
            .Where(w => w.Length > 0)];

    /// <summary>The parts of the material that hold words of the person or their files; pages looked up on the web never count.</summary>
    internal static IEnumerable<string> PersonSources(FactMaterial material) =>
        material.Parts()
            .Where(p => p.Part != MaterialPart.LookedUp && !ReferenceEquals(p.Text, material.FileMap))
            .Select(p => p.Text)
            .Where(t => t.Length > 0);

    private static string? FindQuote(IReadOnlyList<string> sources, string? quote)
    {
        if (string.IsNullOrWhiteSpace(quote))
            return null;
        var words = FactChange.WithoutMarks(quote);
        QuoteHit? loose = null;
        foreach (var source in sources)
        {
            var hit = QuoteMatcher.Locate(source, words);
            if (hit.Found && hit.Exact)
                return hit.Excerpt;
            if (hit.Found)
                loose ??= hit;
        }
        return loose?.Excerpt;
    }

    private static DerivedLength? Derive(ProposedLengthHint? hint, IReadOnlyList<string> sources, ReviewOptions options)
    {
        if (hint is null || FindQuote(sources, hint.Quote) is not { } quote)
            return null;

        var min = Usable(hint.Min);
        var max = Usable(hint.Max);
        if (min is null && max is null)
            return null;
        if (min > max)
            (min, max) = (max, min);

        var unit = hint.Unit?.Trim().ToLowerInvariant();
        var (lengthUnit, low, high, assumption) = unit switch
        {
            "minutes" => PerUnit(options.WordsPerMinute, (110, 150), "a minute"),
            "pages" => PerUnit(options.WordsPerPage, (250, 400), "a page"),
            "words" => (LengthUnit.Words, 1d, 1d, "as stated, with 5 % tolerance"),
            "characters" => (LengthUnit.Characters, 1d, 1d, "as stated, with 5 % tolerance"),
            _ => (LengthUnit.Words, 0d, 0d, string.Empty),
        };
        if (low <= 0 || high <= 0)
            return null;

        var from = Count(min * low);
        var to = Count(max * high);
        if (min is not null && from is null || max is not null && to is null)
            return null;
        var kind = unit is "minutes" or "pages" ? LengthKind.FixedBand : LengthKind.Range;
        return new DerivedLength(new LengthConstraint(lengthUnit, from, to, quote, kind), assumption, quote);
    }

    private static (LengthUnit, double, double, string) PerUnit(string? configured, (int Low, int High) standard, string per)
    {
        var numbers = (configured ?? string.Empty).Split(['-', '–'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var (low, high) = numbers.Length == 2
            && int.TryParse(numbers[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var first)
            && int.TryParse(numbers[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var second)
            && first > 0 && second >= first
                ? (first, second)
                : standard;
        return (LengthUnit.Words, low, high, $"at {low}–{high} words {per}");
    }

    private static double? Usable(double? value) => value is { } number && double.IsFinite(number) && number > 0 ? number : null;

    private static int? Count(double? value) =>
        value is { } number && number >= 1 && number <= MaxDerivedWords * 10d ? (int)Math.Round(number, MidpointRounding.AwayFromZero) : null;

    private static IReadOnlyList<string> Lines(IReadOnlyList<string>? values, int max) =>
        [.. (values ?? []).Select(OneLine).Where(v => v.Length > 0).Take(max)];

    private static string OneLine(string? value) =>
        string.Join(' ', (value ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
}
