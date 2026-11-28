using System.Text.RegularExpressions;
using Geef.Atelier.Core.Configuration;
using Geef.Atelier.Core.Domain.Checks;
using Geef.Atelier.Core.Domain.Writing;

namespace Geef.Atelier.Core.Domain.Review.Style;

/// <summary>The checks of a style edit without an AI model.</summary>
public static partial class StyleGuard
{
    /// <summary>
    /// Fewest words of a section, headings not counted, for which too much cutting is a violation of its own; a shorter section can
    /// be nothing but filler, and the fidelity comparison judges it.
    /// </summary>
    public const int ShrinkFromWords = 40;

    private const int TimeoutMilliseconds = 250;
    private const int MaxViolationsPerCategory = 20;
    private const string DoubleQuoteMarks = "\"„“”«»‟";

    [GeneratedRegex(@"(?:https?://|ftp://|www\.)[^\s<>\[\]""„“”«»`]+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeoutMilliseconds)]
    private static partial Regex UrlPattern();

    [GeneratedRegex(@"\]\(\s*<?([^()\s>]+)>?(?:\s+""[^""\r\n]*"")?\s*\)", RegexOptions.CultureInvariant, TimeoutMilliseconds)]
    private static partial Regex LinkTargetPattern();

    [GeneratedRegex(@"(?<![\p{L}\p{N}._%+-])[\p{L}\p{N}._%+-]{1,64}@[\p{L}\p{N}-]+(?:\.[\p{L}\p{N}-]+)+", RegexOptions.CultureInvariant, TimeoutMilliseconds)]
    private static partial Regex EmailPattern();

    [GeneratedRegex(@"\{\{[^{}\r\n]{1,200}\}\}", RegexOptions.CultureInvariant, TimeoutMilliseconds)]
    private static partial Regex BracePlaceholderPattern();

    [GeneratedRegex(@"(?<!`)(`{1,2})(?!`)([^\r\n]+?)(?<!`)\1(?!`)", RegexOptions.CultureInvariant, TimeoutMilliseconds)]
    private static partial Regex InlineCodePattern();

    [GeneratedRegex(@"^[ \t]*(\d{1,3})[.)][ \t]+(?!(?:Januar|Februar|März|April|Mai|Juni|Juli|August|September|Oktober|November|Dezember|January|February|March|May|June|July|October|December|Quartal|Halbjahr)(?!\p{L}))", RegexOptions.CultureInvariant, TimeoutMilliseconds)]
    private static partial Regex ListNumberPattern();

    [GeneratedRegex(@"^(\s{0,3}#{1,6}\s+)(?:\d{1,3}(?:\.\d{1,3})*[.)]?\s+)", RegexOptions.CultureInvariant, TimeoutMilliseconds)]
    private static partial Regex HeadingNumberPattern();

    [GeneratedRegex(@"[<‹❮⟨＜﹤〈˂](?=\s*[/／]?\s*(?:textsorte|text|befund|auflagen)\b)\s*[/／]?\s*(?:textsorte|text|befund|auflagen)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeoutMilliseconds)]
    private static partial Regex EnvelopeMarkPattern();

    [GeneratedRegex(@"^[ \t]*Einordnung:|^[ \t]*Befund:[ \t\r]*$|Diese Auflagen gelten zusätzlich|‹\s*[/／]?\s*(?:textsorte|text|befund|auflagen)\b", RegexOptions.Multiline | RegexOptions.CultureInvariant, TimeoutMilliseconds)]
    private static partial Regex PromptRemainPattern();

    /// <summary>
    /// The violations of one section. Something the section no longer states is no violation when another section of the same edit
    /// (<see cref="StyleSplitter.Sections"/>) states it before and after the edit: it was a repetition, and the delivered text keeps it
    /// whether that other section is used or reverted. A check that cannot finish within the time limit of its pattern counts as a
    /// violation <see cref="StyleViolationCategories.Unchecked"/> of the section, so that the section is not used.
    /// </summary>
    public static IReadOnlyList<StyleViolation> Compare(StyleSection section, StyleConstraints constraints, StylePassOptions options,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(section);
        ArgumentNullException.ThrowIfNull(constraints);
        ArgumentNullException.ThrowIfNull(options);

        var violations = new List<StyleViolation>();
        if (string.Equals(section.Original, section.Edited, StringComparison.Ordinal))
            return violations;

        var (original, edited) = (section.Original, section.Edited);
        var document = section.Document;
        Func<string, bool> Kept(string kind, Func<string, IEnumerable<string>> read) =>
            key => document?.KeptElsewhere(kind, section, read, key, cancellationToken) ?? false;
        bool Held(string kind, string key, Func<StyleSection, bool> holds) =>
            document?.HeldElsewhere(kind, section, key, holds, cancellationToken) ?? false;
        bool QuotationKept(string inner) => Held("quotation", inner, s =>
        {
            var both = document!.Comparable(s, Comparable);
            return both.Original.Contains(inner, StringComparison.OrdinalIgnoreCase) && both.Edited.Contains(inner, StringComparison.OrdinalIgnoreCase);
        });
        void Add(string category, string? before, string? after)
        {
            if (violations.Count(v => v.Category == category) < MaxViolationsPerCategory)
                violations.Add(new StyleViolation(category, before, after, section.Index));
        }

        var incomplete = false;
        void Check(Action check)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                check();
            }
            catch (RegexMatchTimeoutException)
            {
                incomplete = true;
            }
        }

        Check(() => CompareFacts(NumberFacts.Figures(BodyForFigures(original)), NumberFacts.Figures(BodyForFigures(edited)),
            NumberFacts.Figures(HeadingsForFigures(original)), NumberFacts.Figures(HeadingsForFigures(edited)),
            Kept(StyleViolationCategories.Number, t => NumberFacts.Figures(BodyForFigures(t)).Select(f => f.Key)),
            StyleViolationCategories.Number, Add));
        Check(() => CompareFacts(NumberFacts.CalendarWords(WithoutAddresses(original)), NumberFacts.CalendarWords(WithoutAddresses(edited)),
            [], [], Kept(StyleViolationCategories.DateWord, t => NumberFacts.CalendarWords(WithoutAddresses(t)).Select(f => f.Key)),
            StyleViolationCategories.DateWord, Add));
        Check(() => CompareSets(Links(original), Links(edited), Kept(StyleViolationCategories.Link, Links), StyleViolationCategories.Link, Add));
        Check(() => CompareSets(Matches(EmailPattern(), original), Matches(EmailPattern(), edited),
            Kept(StyleViolationCategories.Email, t => Matches(EmailPattern(), t)), StyleViolationCategories.Email, Add));
        Check(() => CompareSets(Placeholders(original), Placeholders(edited), Kept(StyleViolationCategories.Placeholder, Placeholders),
            StyleViolationCategories.Placeholder, Add));
        Check(() => CompareCode(original, edited, Kept(StyleViolationCategories.Code, MarkdownBlocks.CodeBlocks),
            lost => Held("inline-code", lost, s => s.Original.Contains(lost, StringComparison.Ordinal) && s.Edited.Contains(lost, StringComparison.Ordinal)),
            Add));
        Check(() => CompareQuotations(original, edited, QuotationKept, options, Add));

        if (constraints.StructureFixed)
        {
            Check(() =>
            {
                var before = HeadingTexts(original);
                var after = HeadingTexts(edited);
                if (!before.SequenceEqual(after, StringComparer.Ordinal))
                    Add(StyleViolationCategories.Heading, string.Join(" | ", before), string.Join(" | ", after));
            });
        }

        Check(() =>
        {
            foreach (var passage in constraints.KeepOrDrop)
            {
                var was = QuoteMatcher.Locate(original, passage);
                if (!was.Found || !was.Exact)
                    continue;
                var now = QuoteMatcher.Locate(edited, passage);
                if (now.Found && !now.Exact)
                    Add(StyleViolationCategories.KeepVerbatim, passage, now.Excerpt);
            }
        });

        Check(() =>
        {
            foreach (var term in constraints.RequiredTerms)
            {
                if (ContainsTerm(original, term) && !ContainsTerm(edited, term)
                    && !Held("term", term, s => ContainsTerm(s.Original, term) && ContainsTerm(s.Edited, term)))
                    Add(StyleViolationCategories.RequiredTerm, term, null);
            }
        });

        Check(() =>
        {
            var languageBefore = TextLanguageGuess.Guess(original);
            var languageAfter = TextLanguageGuess.Guess(edited);
            if (languageBefore is not null && languageAfter is not null && languageBefore != languageAfter)
                Add(StyleViolationCategories.Language, LanguageLabel(languageBefore), LanguageLabel(languageAfter));
        });

        if (constraints.NotGerman)
            Check(() => CompareTypography(original, edited, Add));

        if (constraints.Length is null)
        {
            Check(() =>
            {
                var words = BodyWords(original);
                if (words >= ShrinkFromWords && BodyWords(edited) < words * options.HardMinKeptShare)
                    Add(StyleViolationCategories.Shrink, $"{words} words", $"{BodyWords(edited)} words");
            });
        }

        var allowance = Math.Max(original.Length * options.GrowthAllowancePercent / 100, options.GrowthAllowanceChars);
        if (edited.Length > original.Length + allowance)
            Add(StyleViolationCategories.Growth, $"{original.Length} characters", $"{edited.Length} characters");

        Check(() =>
        {
            var marksBefore = EnvelopeMarkPattern().Matches(original).Select(m => AsTag(m.Value)).ToList();
            var marksAfter = EnvelopeMarkPattern().Matches(edited).Select(m => AsTag(m.Value)).ToList();
            if (marksBefore.Count != marksAfter.Count)
            {
                var more = marksAfter.Count > marksBefore.Count;
                var mark = (more ? marksAfter.Except(marksBefore) : marksBefore.Except(marksAfter)).FirstOrDefault()
                    ?? (more ? marksAfter[0] : marksBefore[0]);
                Add(StyleViolationCategories.Envelope, more ? null : mark, more ? mark : null);
            }
            else if (PromptRemainPattern().Match(edited) is { Success: true } remain && !PromptRemainPattern().IsMatch(original))
            {
                Add(StyleViolationCategories.Envelope, null, remain.Value.Trim());
            }
        });

        if (incomplete)
            Add(StyleViolationCategories.Unchecked, null, null);

        return violations;
    }

    private static string AsTag(string mark) => "<" + mark[1..];

    /// <summary>
    /// The violations of the assembled text as a whole: checks the best version passes and the assembled text does not, and a length
    /// limit the edit does not keep word for word (<see cref="StyleLengthRule"/>), which then stands for the length check.
    /// <see cref="StyleViolation.Original"/> says what has to hold again, in words of the request where the check has them, for a
    /// length limit the limit itself; <see cref="StyleViolation.Found"/> is a wrong calculation the assembled text states or its
    /// length, otherwise <c>null</c>.
    /// </summary>
    public static IReadOnlyList<StyleViolation> CheckWhole(string champion, string assembled, OrderConstraints constraints,
        bool revision, DerivedLength? length)
    {
        var before = CheckKeys.Of(FindingAcceptance.Checks(champion, constraints, revision, length))
            .ToDictionary(c => c.Key, c => c.Result, StringComparer.Ordinal);
        var lengths = new List<StyleViolation>();
        var lengthCodes = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (code, asked) in new[] { (DraftCheckCodes.Length, constraints.Length), (DraftCheckCodes.DerivedLength, length?.Band) })
        {
            if (asked is not null && LengthViolation(champion, assembled, asked) is { } missed)
            {
                lengths.Add(missed);
                lengthCodes.Add(code);
            }
        }

        return
        [
            .. lengths,
            .. CheckKeys.Of(FindingAcceptance.Checks(assembled, constraints, revision, length))
                .Where(c => !c.Result.Passed && !lengthCodes.Contains(c.Result.Code) && (!before.TryGetValue(c.Key, out var was) || was.Passed))
                .Select(c => c.Result.Code == DraftCheckCodes.Arithmetic
                    ? new StyleViolation(StyleViolationCategories.CheckRegression, "Die Rechnungen im Text stimmen", c.Result.Quote,
                        StyleViolation.WholeText)
                    : new StyleViolation(StyleViolationCategories.CheckRegression, Requirement(c.Result, constraints), null,
                        StyleViolation.WholeText)),
        ];
    }

    private static StyleViolation? LengthViolation(string champion, string assembled, LengthConstraint asked)
    {
        if (StyleLengthRule.Bounds(asked, StyleLengthRule.Count(champion, asked)) is not { } bounds)
            return null;
        var count = StyleLengthRule.Count(assembled, asked);
        if (!(count < bounds.Low) && !(count > bounds.High))
            return null;
        var unit = asked.Unit == LengthUnit.Words ? "Wörter" : "Zeichen";
        return new StyleViolation(StyleViolationCategories.CheckRegression,
            $"Länge des ganzen Textes: {StylePassEnvelope.LengthBounds(bounds.Low, bounds.High)} {unit}", $"{count} {unit}",
            StyleViolation.WholeText);
    }

    private static string Requirement(DraftCheckResult check, OrderConstraints constraints)
    {
        if (!string.IsNullOrWhiteSpace(check.Quote))
            return check.Quote;
        return check.Code switch
        {
            DraftCheckCodes.Empty => "Der Text ist nicht leer",
            DraftCheckCodes.Preamble => "Der Text beginnt ohne Vorbemerkung an den Leser",
            DraftCheckCodes.Language when constraints.Language is { } language => LanguageLabel(language),
            DraftCheckCodes.Placeholders => "Der Text hat keine Platzhalter",
            _ => "Alle Vorgaben des Auftrags bleiben erfüllt",
        };
    }

    private static string LanguageLabel(string code) => code switch
    {
        "de" => "Sprache Deutsch",
        "en" => "Sprache Englisch",
        _ => "Sprache des Originals",
    };

    /// <summary>The text from the sections, with the original of every section in <paramref name="reverted"/> (section indexes).</summary>
    public static string Assemble(IReadOnlyList<StyleSection> sections, IReadOnlySet<int> reverted)
    {
        ArgumentNullException.ThrowIfNull(sections);
        ArgumentNullException.ThrowIfNull(reverted);
        return string.Join(StyleSplitter.PieceSeparator,
            sections.Select(s => reverted.Contains(s.Index) ? s.Original : s.Edited).Where(t => t.Length > 0));
    }

    /// <summary>Number of headings of <paramref name="original"/> that <paramref name="delivered"/> no longer has.</summary>
    public static int RemovedHeadings(string original, string delivered)
    {
        var left = HeadingTexts(delivered).GroupBy(h => h, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);
        var removed = 0;
        foreach (var heading in HeadingTexts(original))
        {
            if (left.TryGetValue(heading, out var count) && count > 0)
                left[heading] = count - 1;
            else
                removed++;
        }
        return removed;
    }

    private static List<string> HeadingTexts(string text) =>
        [.. MarkdownBlocks.Headings(text).Select(h => QuoteMatcher.StripInlineMarkup(h.Text.Trim()).Trim())];

    private static string BodyForFigures(string text) =>
        string.Join('\n', MarkdownBlocks.Lines(text)
            .Where(l => l.HeadingLevel == 0)
            .Select(l => l.InCode ? l.Text : ListNumberPattern().Replace(WithoutAddresses(l.Text), string.Empty)));

    private static string HeadingsForFigures(string text) =>
        string.Join('\n', MarkdownBlocks.Headings(text).Select(h => HeadingNumberPattern().Replace(WithoutAddresses(h.Text), "$1")));

    private static string WithoutAddresses(string text) => EmailPattern().Replace(UrlPattern().Replace(text, " "), " ");

    private static void CompareFacts(IReadOnlyList<TextFact> original, IReadOnlyList<TextFact> edited,
        IReadOnlyList<TextFact> originalHeadings, IReadOnlyList<TextFact> editedHeadings, Func<string, bool> keptElsewhere,
        string category, Action<string, string?, string?> add)
    {
        var there = edited.Concat(editedHeadings).Select(f => f.Key).ToHashSet(StringComparer.Ordinal);
        foreach (var fact in original.Where(f => f.Required && !there.Contains(f.Key)).DistinctBy(f => f.Key))
        {
            if (!keptElsewhere(fact.Key))
                add(category, fact.Display, null);
        }
        var known = original.Concat(originalHeadings).Select(f => f.Key).ToHashSet(StringComparer.Ordinal);
        foreach (var fact in edited.Where(f => f.Required && !known.Contains(f.Key)).DistinctBy(f => f.Key))
            add(category, null, fact.Display);
    }

    private static void CompareSets(HashSet<string> original, HashSet<string> edited, Func<string, bool> keptElsewhere, string category,
        Action<string, string?, string?> add)
    {
        foreach (var lost in original.Except(edited).Where(l => !keptElsewhere(l)))
            add(category, lost, null);
        foreach (var added in edited.Except(original))
            add(category, null, added);
    }

    private static HashSet<string> Matches(Regex pattern, string text) =>
        [.. pattern.Matches(text).Select(m => m.Value.TrimEnd('.'))];

    private static HashSet<string> Links(string text)
    {
        var links = UrlPattern().Matches(text).Select(m => TrimAddress(m.Value)).ToHashSet(StringComparer.Ordinal);
        foreach (Match match in LinkTargetPattern().Matches(text))
        {
            var target = match.Groups[1].Value;
            if (!UrlPattern().IsMatch(target))
                links.Add(target);
        }
        return links;
    }

    private static string TrimAddress(string address)
    {
        while (address.Length > 0)
        {
            var last = address[^1];
            if (last is '.' or ',' or ';' or ':' or '!' or '?' or '\'' or '*' or '_'
                || last == ')' && address.Count(c => c == ')') > address.Count(c => c == '('))
                address = address[..^1];
            else
                break;
        }
        return address;
    }

    private static HashSet<string> Placeholders(string text)
    {
        var prose = MarkdownBlocks.WithoutCodeBlocks(text);
        var found = DraftCheckEvaluator.FindPlaceholders(prose).ToHashSet(StringComparer.Ordinal);
        found.UnionWith(BracePlaceholderPattern().Matches(prose).Select(m => m.Value));
        return found;
    }

    private static void CompareCode(string original, string edited, Func<string, bool> keptElsewhere, Func<string, bool> inlineElsewhere,
        Action<string, string?, string?> add)
    {
        var blocksBefore = MarkdownBlocks.CodeBlocks(original).ToHashSet(StringComparer.Ordinal);
        var blocksAfter = MarkdownBlocks.CodeBlocks(edited).ToHashSet(StringComparer.Ordinal);
        CompareSets(blocksBefore, blocksAfter, keptElsewhere, StyleViolationCategories.Code, add);

        var inlineBefore = InlineCode(original);
        var inlineAfter = InlineCode(edited);
        foreach (var added in inlineAfter.Except(inlineBefore))
            add(StyleViolationCategories.Code, null, added);
        foreach (var lost in inlineBefore.Except(inlineAfter))
        {
            if (!edited.Contains(lost, StringComparison.Ordinal) && !inlineElsewhere(lost))
                add(StyleViolationCategories.Code, lost, null);
        }
    }

    private static HashSet<string> InlineCode(string text) =>
        [.. InlineCodePattern().Matches(MarkdownBlocks.WithoutCodeBlocks(text)).Select(m => m.Groups[2].Value.Trim()).Where(c => c.Length > 0)];

    private static void CompareQuotations(string original, string edited, Func<string, bool> keptElsewhere, StylePassOptions options,
        Action<string, string?, string?> add)
    {
        string? result = null;
        foreach (var quotation in Quotations.Of(original))
        {
            var words = quotation.Inner.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Count(w => w.Any(char.IsLetter));
            if (!quotation.Block && words < options.QuotationMinWords && !quotation.SpeechIntroduced)
                continue;
            var inner = Comparable(quotation.Inner);
            if (inner.Length == 0)
                continue;
            result ??= Comparable(edited);
            if (!result.Contains(inner, StringComparison.OrdinalIgnoreCase) && !keptElsewhere(inner))
                add(StyleViolationCategories.Quotation, quotation.Inner, null);
        }
    }

    private static string Comparable(string text)
    {
        var normalized = QuoteVerifier.Normalize(QuoteMatcher.StripInlineMarkup(text));
        return normalized.Replace("\"", string.Empty).Replace("'", string.Empty).Trim(' ', '.', ',', ';', ':', '!', '?', '-');
    }

    private static bool ContainsTerm(string text, string term) =>
        !string.IsNullOrWhiteSpace(term)
        && Regex.IsMatch(text, $@"(?<![\p{{L}}\p{{N}}]){Regex.Escape(term)}", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
            TimeSpan.FromMilliseconds(TimeoutMilliseconds));

    private static void CompareTypography(string original, string edited, Action<string, string?, string?> add)
    {
        var before = MarkdownBlocks.WithoutCodeBlocks(original);
        var after = MarkdownBlocks.WithoutCodeBlocks(edited);
        foreach (var mark in DoubleQuoteMarks.Where(m => after.Contains(m) && !before.Contains(m)))
            add(StyleViolationCategories.Typography, null, mark.ToString());
        foreach (var dash in new[] { "—", "–", " - " })
        {
            if (after.Contains(dash, StringComparison.Ordinal) && !before.Contains(dash, StringComparison.Ordinal))
                add(StyleViolationCategories.Typography, null, dash.Trim());
        }
    }

    private static int BodyWords(string text) =>
        DraftCheckEvaluator.CountWords(string.Join('\n', text.Split('\n').Where(l => !l.TrimStart().StartsWith('#'))));
}
