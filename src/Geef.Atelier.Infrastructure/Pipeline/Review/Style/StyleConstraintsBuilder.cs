using System.Globalization;
using Geef.Atelier.Core.Configuration;
using Geef.Atelier.Core.Domain.Checks;
using Geef.Atelier.Core.Domain.FactCheck;
using Geef.Atelier.Core.Domain.Review;
using Geef.Atelier.Core.Domain.Review.Style;
using Geef.Atelier.Core.Domain.Writing;

namespace Geef.Atelier.Infrastructure.Pipeline.Review.Style;

/// <summary>
/// The conditions of a style attempt, worked out from the ledger of the run: for the whole text, for one piece of a split text and
/// the lines of a second attempt.
/// </summary>
internal static class StyleConstraintsBuilder
{
    /// <summary>Characters of a new passage that are quoted at most.</summary>
    public const int MaxNewPassageChars = 200;

    /// <summary>
    /// Most new passages the note about an already edited text names; a text with more is mostly new and gets the whole edit.
    /// </summary>
    public const int MaxNewPassages = 60;

    /// <summary>Characters of a quote in a line of a second attempt at most.</summary>
    public const int MaxRetryQuoteChars = 400;

    private const string ChangedLine = "- Im vorigen Durchgang verändert und jetzt beizubehalten: „{0}“.";
    private const string LostLine = "- Diese Angabe fehlte im vorigen Durchgang und steht wieder im Text: „{0}“.";
    private const string AddedLine = "- Diese Aussage stand im vorigen Durchgang im Text, aber nicht im Original, und entfällt: „{0}“.";
    private const string RequirementLine = "- Diese Vorgabe bleibt erfüllt: {0}.";
    private const string ShrinkLine = "- Der vorige Durchgang hat zu viel gestrichen. Streiche nur Sätze, die keine Angabe tragen.";

    /// <summary>A line of a second attempt and the quote of the text it is about, if any.</summary>
    internal sealed record RetryLine(string Line, string? Anchor);

    /// <summary>The conditions of the whole best version for the attempt <paramref name="input"/>.</summary>
    public static (StyleConstraints Constraints, IReadOnlyList<RetryLine> Retry) Build(StyleEditInput input, IStyleLedger ledger,
        StylePassOptions options)
    {
        var champion = ledger.ChampionText;
        var rubric = ledger.Rubric;
        var checks = DraftCheckEvaluator.Evaluate(champion, input.Constraints);
        var length = LengthFor(input, rubric, checks);
        var alreadyEdited = options.AlreadyEditedNote && !string.IsNullOrWhiteSpace(input.Seed)
            && ledger.Predecessor is { StyleDelivered: true };
        var newPassages = alreadyEdited ? NewPassagesFor(input.Seed!, champion) : [];
        if (newPassages.Count > MaxNewPassages)
            (alreadyEdited, newPassages) = (false, []);
        var retry = input.Attempt > 1 ? RetryLinesFor(input.Iteration, ledger.StyleRounds, rubric) : [];

        var constraints = new StyleConstraints(
            length,
            Count(champion, length),
            RequiredTermsFor(input.Constraints, checks),
            KeepOrDropFor(ledger.ChampionFindings, CarriedFactPassages(ledger.Predecessor, champion)),
            rubric?.StructureFixed ?? false,
            TextLanguageGuess.Guess(champion) is { } language && language != "de",
            alreadyEdited,
            newPassages,
            false,
            [.. retry.Select(r => r.Line)]);
        return (constraints, retry);
    }

    /// <summary>
    /// The conditions of the piece <paramref name="index"/> of a split text: marked as an excerpt, with its share of the length band
    /// and only the passages and lines that concern it. A text of one piece keeps <paramref name="whole"/>.
    /// </summary>
    public static StyleConstraints ForPiece(StyleConstraints whole, IReadOnlyList<RetryLine> retry, IReadOnlyList<string> pieces,
        int index)
    {
        if (pieces.Count <= 1)
            return whole;

        var piece = pieces[index];
        var count = Count(piece, whole.Length);
        var share = whole.CurrentCount > 0 ? (double)count / whole.CurrentCount : 1d / pieces.Count;
        var length = whole.Length is { } band
            ? band with
            {
                Min = band.Min is { } min ? (int)Math.Floor(min * share) : null,
                Max = band.Max is { } max ? (int)Math.Ceiling(max * share) : null,
            }
            : null;

        var flat = pieces.Select(Collapse).ToList();
        bool Concerns(string quote)
        {
            var sought = Collapse(quote);
            return flat[index].Contains(sought, StringComparison.Ordinal) || !flat.Any(p => p.Contains(sought, StringComparison.Ordinal));
        }

        return whole with
        {
            Length = length,
            CurrentCount = count,
            RequiredTerms = [.. whole.RequiredTerms.Where(t => piece.Contains(t, StringComparison.OrdinalIgnoreCase))],
            KeepOrDrop = [.. whole.KeepOrDrop.Where(Concerns)],
            NewPassages = [.. whole.NewPassages.Where(p => Concerns(p.TrimEnd('…')))],
            Excerpt = true,
            RetryLines = [.. retry.Where(r => r.Anchor is null || Concerns(r.Anchor)).Select(r => r.Line)],
        };
    }

    /// <summary>The kinds of condition lines (<see cref="StyleAuflagenKinds"/>) the sent conditions hold.</summary>
    public static IReadOnlyList<string> Kinds(IReadOnlyList<StyleConstraints> sent)
    {
        var kinds = new List<string>();
        void Add(string kind, Func<StyleConstraints, bool> holds)
        {
            if (sent.Any(holds))
                kinds.Add(kind);
        }

        Add(StyleAuflagenKinds.Length, c => c.Length is not null);
        Add(StyleAuflagenKinds.RequiredTerms, c => c.RequiredTerms.Count > 0);
        Add(StyleAuflagenKinds.KeepOrDrop, c => c.KeepOrDrop.Count > 0);
        Add(StyleAuflagenKinds.Headings, c => c.StructureFixed);
        Add(StyleAuflagenKinds.NotGerman, c => c.NotGerman);
        Add(StyleAuflagenKinds.AlreadyEdited, c => c.AlreadyEdited);
        Add(StyleAuflagenKinds.Excerpt, c => c.Excerpt);
        Add(StyleAuflagenKinds.Retry, c => c.RetryLines.Count > 0);
        return kinds;
    }

    /// <summary>
    /// The lines of a second attempt from everything the earlier style rounds rejected: the checks without a model, the comparison
    /// and the checks of the whole text. A round without an answer adds nothing, so a second attempt after a service failure sends
    /// the same request.
    /// </summary>
    internal static IReadOnlyList<RetryLine> RetryLinesFor(int iteration, IReadOnlyList<StyleRound> rounds, ReviewRubric? rubric)
    {
        var violations = rounds
            .Where(r => r.Attempt.Iteration < iteration)
            .SelectMany(r => (r.Guard?.Violations ?? []).Concat(r.Fidelity?.Violations ?? []).Concat(r.Settlement?.WholeViolations ?? []));

        var lines = new List<RetryLine>();
        foreach (var violation in violations)
        {
            if (LineFor(violation, rubric) is { } line && !lines.Any(l => l.Line == line.Line))
                lines.Add(line);
        }
        return lines;
    }

    private static RetryLine? LineFor(StyleViolation violation, ReviewRubric? rubric)
    {
        var original = Quote(violation.Original);
        var found = Quote(violation.Found);
        switch (violation.Category)
        {
            case StyleViolationCategories.Shrink:
                return new RetryLine(ShrinkLine, null);

            case StyleViolationCategories.RequirementBroken:
            case StyleViolationCategories.CheckRegression:
                var criterion = rubric?.Criteria.FirstOrDefault(c => Names(c, violation.Original) || Names(c, violation.Found));
                var asked = Quote(criterion?.Requirement) ?? original ?? found;
                return asked is null ? null : new RetryLine(Format(RequirementLine, asked.TrimEnd('.', ' ')), null);

            case StyleViolationCategories.Lost:
                return original is null ? null : new RetryLine(Format(LostLine, original), violation.Original);

            case StyleViolationCategories.Added:
                return (found ?? original) is { } added ? new RetryLine(Format(AddedLine, added), null) : null;

            default:
                if (original is not null)
                    return new RetryLine(Format(ChangedLine, original), violation.Original);
                return found is null ? null : new RetryLine(Format(AddedLine, found), null);
        }
    }

    private static bool Names(ReviewCriterion criterion, string? value) =>
        value is not null && (string.Equals(criterion.Id, value, StringComparison.Ordinal)
            || string.Equals(criterion.Requirement, value, StringComparison.Ordinal)
            || string.Equals(criterion.Quote, value, StringComparison.Ordinal));

    private static string Collapse(string value) => string.Join(' ', value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private static string Format(string line, string value) => string.Format(CultureInfo.InvariantCulture, line, value);

    private static string? Quote(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;
        var line = Collapse(value);
        return line.Length <= MaxRetryQuoteChars ? line : line[..MaxRetryQuoteChars].TrimEnd() + "…";
    }

    private static LengthConstraint? LengthFor(StyleEditInput input, ReviewRubric? rubric, IReadOnlyList<DraftCheckResult> checks)
    {
        if (input.Constraints.Length is not { } asked)
            return rubric?.Length?.Band;
        if (!input.Revision)
            return asked;
        return checks.Any(c => c.Code == DraftCheckCodes.Length && c.Passed) ? asked : null;
    }

    private static int Count(string text, LengthConstraint? length) =>
        length?.Unit == LengthUnit.Characters ? DraftCheckEvaluator.CountCharacters(text) : DraftCheckEvaluator.CountWords(text);

    private static IReadOnlyList<string> RequiredTermsFor(OrderConstraints constraints, IReadOnlyList<DraftCheckResult> checks)
    {
        var results = checks.Where(c => c.Code == DraftCheckCodes.RequiredTerm).ToList();
        return [.. constraints.RequiredTerms.Where((_, i) => i < results.Count && results[i].Passed).Select(r => r.Term)];
    }

    private static IReadOnlyList<string> KeepOrDropFor(IReadOnlyList<ReviewFinding> findings, IEnumerable<string> carried) =>
        [.. findings
            .Where(f => f.Source == FindingSource.Facts && f.Disposition != FindingDisposition.Unverified
                && !string.IsNullOrWhiteSpace(f.Excerpt))
            .Select(f => f.Excerpt!.Trim())
            .Concat(carried)
            .Distinct(StringComparer.Ordinal)];

    /// <summary>
    /// The open fact passages of the report of the earlier run that stand in <paramref name="champion"/>, for a run that only catches
    /// up the style edit and checks no facts itself; passages the person never saw are left out.
    /// </summary>
    private static IEnumerable<string> CarriedFactPassages(ReviewPredecessor? predecessor, string champion) =>
        predecessor is { RestyleOnly: true, Report.FactCheck: { } facts }
            ? facts.Open
                .Where(f => f.Kind != FactFindingKind.SourceConflict && !string.IsNullOrWhiteSpace(f.TextQuote)
                    && (facts.State != FactCheckState.NotShown || f.FromVersion is not null)
                    && QuoteMatcher.Locate(champion, f.TextQuote) is { Found: true, Exact: true })
                .Select(f => f.TextQuote!.Trim())
            : [];

    private static IReadOnlyList<string> NewPassagesFor(string seed, string champion) =>
        [.. ParagraphDiff.Compute(seed, champion)
            .Where(c => c.Op == ParagraphDiff.Op.Insert)
            .Select(c => Collapse(c.Text))
            .Select(p => p.Length <= MaxNewPassageChars ? p : p[..(MaxNewPassageChars - 1)].TrimEnd() + "…")];
}
