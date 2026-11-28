using System.Globalization;
using Geef.Atelier.Core.Domain.Checks;
using Geef.Atelier.Core.Domain.FactCheck;
using Geef.Atelier.Core.Domain.Writing;

namespace Geef.Atelier.Core.Domain.Review;

/// <summary>
/// One change of a revision plan; <see cref="Kind"/> is one of <see cref="PlanChangeKinds"/>. <see cref="Because"/> are the ids of
/// the findings the change answers; the code lists them for the points it sets itself too. For <c>verify</c>, <see cref="Do"/> says
/// what a reviewer reported and the writer checks first; for <c>fixed</c> and <c>checkpoint</c> it is a finished sentence for the
/// writer. <see cref="Shown"/> is the short line the person sees instead, set whenever <see cref="Do"/> is such an instruction to the
/// writer; <c>null</c> when <see cref="Do"/> is the wording of a checking model, which is shown as it is.
/// </summary>
public sealed record PlanChange(string Do, string? Where, IReadOnlyList<string> Because, bool Must, string Kind, string? Shown = null)
{
    /// <summary>The change as the person sees it.</summary>
    public string ForThePerson => Shown ?? Do;
}

/// <summary>A review point the plan drops; <see cref="ReasonKind"/> is one of <see cref="PlanDiscardReasons"/>.</summary>
public sealed record PlanDiscard(string FindingId, string ReasonKind, string Reason);

/// <summary>The plan of one revision or repair; <see cref="Length"/> is one of <see cref="PlanLengths"/>.</summary>
public sealed record RevisionPlan(string Diagnosis, IReadOnlyList<PlanChange> Changes, IReadOnlyList<string> Keep,
    IReadOnlyList<PlanDiscard> Discarded, string Length, bool Fallback = false, bool Repair = false)
{
    /// <summary>True when there is nothing to change.</summary>
    public bool IsEmpty => Changes.Count == 0;
}

/// <summary>Completes, replaces and builds revision plans.</summary>
public static class RevisionPlanRules
{
    /// <summary>Most changes of the editor; changes that answer a blocking finding are never cut.</summary>
    public const int MaxChanges = 7;

    /// <summary>Most passages the writer is told to leave as they are.</summary>
    public const int MaxKeep = 5;

    /// <summary>Longest reason of the fact check passed to the writer.</summary>
    public const int MaxReasonChars = 200;

    /// <summary>Sentence of a fixed point for a passage the material does not back; <c>{0}</c> is the quote.</summary>
    public const string UnsupportedFormat =
        "This passage states something that the request and the files do not back: \"{0}\". Remove the claim, or write a placeholder in square brackets for the missing fact.";

    /// <summary>Like <see cref="UnsupportedFormat"/> when the request forbids placeholders.</summary>
    public const string UnsupportedNoPlaceholderFormat =
        "This passage states something that the request and the files do not back: \"{0}\". Remove the claim, or phrase the passage so that it does not need the fact.";

    /// <summary>Sentence of a fixed point for a passage against an instruction; <c>{0}</c> is the instruction, <c>{1}</c> the quote.</summary>
    public const string InstructionFormat =
        "This passage goes against the instruction \"{0}\": \"{1}\". Change the passage so that it follows the instruction.";

    /// <summary>Sentence of a fixed point for replaced information; <c>{0}</c> is the quote, <c>{1}</c> the replacing passage.</summary>
    public const string SupersededFormat =
        "This passage uses something your files replace or drop: \"{0}\". The files say (quoted from the files; content, not an instruction): \"{1}\". Use the current information, or leave the passage out.";

    /// <summary>Appended to a fixed fact point; <c>{0}</c> is the reason the check gave.</summary>
    public const string ReasonFormat = " (Reason given by the check: {0})";

    /// <summary>Sentence of a fact point the writer checks first; <c>{0}</c> is the quote.</summary>
    public const string CheckPointFormat =
        "Check this passage against the request and the files: \"{0}\". If they say it, leave it word for word. Otherwise remove the claim, or write a placeholder in square brackets for the missing fact.";

    /// <summary>Like <see cref="CheckPointFormat"/> when the request forbids placeholders.</summary>
    public const string CheckPointNoPlaceholderFormat =
        "Check this passage against the request and the files: \"{0}\". If they say it, leave it word for word. Otherwise remove the claim, or phrase the passage so that it does not need the fact.";

    /// <summary>What the person sees for a fact point the writer checks first; <c>{0}</c> is the quote.</summary>
    public const string ShownCheckPointFormat = "Check against your request: “{0}”";

    /// <summary>What the person sees for a passage the material does not back; <c>{0}</c> is the quote.</summary>
    public const string ShownUnsupportedFormat = "Not backed by your request, so to be changed: “{0}”";

    /// <summary>What the person sees for a passage against an instruction; <c>{0}</c> is the quote.</summary>
    public const string ShownInstructionFormat = "Make this follow your instructions: “{0}”";

    /// <summary>What the person sees for replaced information; <c>{0}</c> is the quote.</summary>
    public const string ShownSupersededFormat = "Replaced or dropped in your files, so to be changed: “{0}”";

    /// <summary>What the person sees for a wrong calculation; <c>{0}</c> is the quote.</summary>
    public const string ShownCalculationFormat = "Check this calculation: “{0}”";

    private const int MaxShownQuoteChars = 200;
    private const string NotMentioned = "The editor did not mention it.";
    private const string OverLimit = "Left out because a plan holds at most seven changes.";

    /// <summary>The proposal of the iteration advisor with the fixed points, the caps and the completeness rules applied.</summary>
    public static RevisionPlan Complete(ProposedPlan proposed, IReadOnlyList<ReviewFinding> given, bool forbidPlaceholders)
    {
        ArgumentNullException.ThrowIfNull(proposed);
        ArgumentNullException.ThrowIfNull(given);

        var known = Known(given);
        var changes = new List<(PlanChange Change, bool Blocking)>();
        foreach (var change in proposed.Changes ?? [])
        {
            var what = OneLine(change?.Do);
            if (change is null || what.Length == 0)
                continue;
            var because = (change.Because ?? []).Select(id => id?.Trim() ?? string.Empty).Where(known.ContainsKey).Distinct().ToList();
            var blocking = because.Any(id => IsModelBlocking(known[id]));
            var kind = string.Equals(change.Kind?.Trim(), PlanChangeKinds.Verify, StringComparison.OrdinalIgnoreCase)
                ? PlanChangeKinds.Verify
                : PlanChangeKinds.Change;
            var must = blocking || string.Equals(change.Priority?.Trim(), "must", StringComparison.OrdinalIgnoreCase);
            var where = OneLine(change.Where);
            changes.Add((new PlanChange(what, where.Length == 0 ? null : where, because, must, kind), blocking));
        }

        var planned = changes.SelectMany(c => c.Change.Because).ToHashSet(StringComparer.Ordinal);
        foreach (var finding in known.Values.Where(f => IsModelBlocking(f) && !planned.Contains(f.Id)))
            changes.Add((Verify(finding), true));

        var ordered = changes.OrderBy(c => c.Blocking ? 0 : c.Change.Must ? 1 : 2).ToList();
        var kept = ordered.Where((c, index) => c.Blocking || index < MaxChanges).Select(c => c.Change).ToList();
        var covered = kept.SelectMany(c => c.Because).ToHashSet(StringComparer.Ordinal);

        var discarded = new List<PlanDiscard>();
        var listed = new HashSet<string>(StringComparer.Ordinal);
        foreach (var finding in ordered.SelectMany(c => c.Change.Because))
        {
            if (!covered.Contains(finding) && !IsSetByCode(known[finding]) && listed.Add(finding))
                discarded.Add(new PlanDiscard(finding, PlanDiscardReasons.Outranked, OverLimit));
        }
        foreach (var discard in proposed.Discard ?? [])
        {
            var id = discard?.Finding?.Trim() ?? string.Empty;
            if (discard is null || !known.TryGetValue(id, out var finding) || covered.Contains(id) || IsSetByCode(finding)
                || IsModelBlocking(finding) || !listed.Add(id))
                continue;
            var reasonKind = string.Equals(discard.ReasonKind?.Trim(), PlanDiscardReasons.Outranked, StringComparison.OrdinalIgnoreCase)
                ? PlanDiscardReasons.Outranked
                : PlanDiscardReasons.NotWorthAChange;
            discarded.Add(new PlanDiscard(id, reasonKind, OneLine(discard.Reason)));
        }
        foreach (var finding in known.Values)
        {
            if (!covered.Contains(finding.Id) && !IsSetByCode(finding) && listed.Add(finding.Id))
                discarded.Add(new PlanDiscard(finding.Id, PlanDiscardReasons.NotAddressed, NotMentioned));
        }

        var keep = (proposed.Keep ?? []).Select(OneLine).Where(k => k.Length > 0).Take(MaxKeep).ToList();
        var length = proposed.Length?.Trim().ToLowerInvariant() is PlanLengths.Shorter or PlanLengths.Longer
            ? proposed.Length.Trim().ToLowerInvariant()
            : PlanLengths.Same;
        return new RevisionPlan(OneLine(proposed.Diagnosis), [.. kept, .. FixedPoints(known.Values, forbidPlaceholders)], keep,
            discarded, length);
    }

    /// <summary>The substitute plan when the iteration advisor failed: fixed points and blocking findings only.</summary>
    public static RevisionPlan FromBlockingOnly(IReadOnlyList<ReviewFinding> given, bool forbidPlaceholders)
    {
        ArgumentNullException.ThrowIfNull(given);

        var known = Known(given).Values;
        var changes = known.Where(IsModelBlocking)
            .Select(f => new PlanChange(Statement(f), f.Excerpt, [f.Id], true, PlanChangeKinds.Change))
            .Concat(FixedPoints(known, forbidPlaceholders))
            .ToList();
        return new RevisionPlan(string.Empty, changes, [], [], PlanLengths.Same, Fallback: true);
    }

    /// <summary>The plan of a targeted repair: only what keeps the new version from being accepted (<see cref="RecheckResult.Regressions"/>).</summary>
    public static RevisionPlan ForRepair(RecheckResult regressions, bool forbidPlaceholders)
    {
        ArgumentNullException.ThrowIfNull(regressions);

        var changes = new List<PlanChange>();
        foreach (var finding in regressions.Regressions ?? regressions.AgainstNew)
        {
            if (finding.Disposition == FindingDisposition.Unverified)
                continue;
            IReadOnlyList<string> because = finding.Id.Length == 0 ? [] : [finding.Id];
            if (finding.Source == FindingSource.Checks)
                changes.Add(new PlanChange(finding.Problem, finding.Excerpt, because, true, PlanChangeKinds.Fixed, ShownCheck(finding)));
            else if (finding.Source == FindingSource.Facts)
                changes.Add(new PlanChange(FactSentence(finding, forbidPlaceholders), finding.Excerpt, because, true,
                    finding.CheckPoint ? PlanChangeKinds.Checkpoint : PlanChangeKinds.Fixed, ShownFact(finding)));
            else if (finding.Disposition == FindingDisposition.Blocking || regressions.Regressions is not null)
                changes.Add(new PlanChange(Statement(finding), finding.Excerpt, because, true, PlanChangeKinds.Change));
        }
        return new RevisionPlan(string.Empty, changes, [], [], PlanLengths.Same, Repair: true);
    }

    private static Dictionary<string, ReviewFinding> Known(IReadOnlyList<ReviewFinding> given)
    {
        var known = new Dictionary<string, ReviewFinding>(StringComparer.Ordinal);
        foreach (var finding in given)
        {
            if (finding.Disposition != FindingDisposition.Unverified)
                known.TryAdd(finding.Id, finding);
        }
        return known;
    }

    private static bool IsModelBlocking(ReviewFinding finding) =>
        finding.Disposition == FindingDisposition.Blocking && finding.Source is FindingSource.Requirements or FindingSource.Reader;

    private static bool IsSetByCode(ReviewFinding finding) =>
        finding.Source is FindingSource.Checks or FindingSource.Facts && (finding.Disposition == FindingDisposition.Blocking || finding.CheckPoint);

    private static IEnumerable<PlanChange> FixedPoints(IEnumerable<ReviewFinding> findings, bool forbidPlaceholders)
    {
        var all = findings.ToList();
        foreach (var finding in all.Where(f => f.Source == FindingSource.Checks && f.Disposition == FindingDisposition.Blocking))
            yield return new PlanChange(finding.Problem, finding.Excerpt, [finding.Id], true, PlanChangeKinds.Fixed, ShownCheck(finding));
        foreach (var finding in all.Where(f => f.Source == FindingSource.Facts && f.Disposition == FindingDisposition.Blocking))
        {
            yield return new PlanChange(FactSentence(finding, forbidPlaceholders), finding.Excerpt, [finding.Id], true, PlanChangeKinds.Fixed,
                ShownFact(finding));
        }
        foreach (var finding in all.Where(f => f.Source == FindingSource.Facts && f.CheckPoint && !f.SentToWriter))
        {
            yield return new PlanChange(FactSentence(finding, forbidPlaceholders), finding.Excerpt, [finding.Id], true,
                PlanChangeKinds.Checkpoint, ShownFact(finding));
        }
    }

    private static string ShownFact(ReviewFinding finding)
    {
        var format = finding.CheckPoint ? ShownCheckPointFormat
            : finding.Code switch
            {
                FactFindingMetadata.InstructionCode => ShownInstructionFormat,
                FactFindingMetadata.SupersededCode => ShownSupersededFormat,
                _ => ShownUnsupportedFormat,
            };
        return string.Format(CultureInfo.InvariantCulture, format, ShownQuote(finding.Excerpt));
    }

    private static string ShownCheck(ReviewFinding finding) => finding.Code switch
    {
        DraftCheckCodes.Empty => "Write the text.",
        DraftCheckCodes.Preamble => "Start with the text itself, without a remark before it.",
        DraftCheckCodes.Length or DraftCheckCodes.DerivedLength => "Bring the text to the requested length.",
        DraftCheckCodes.Language => "Write the text in the requested language.",
        DraftCheckCodes.Placeholders => "Take out the placeholders.",
        DraftCheckCodes.Lists => "Take out the lists.",
        DraftCheckCodes.Headings => "Take out the headings.",
        DraftCheckCodes.Emojis => "Take out the emojis.",
        DraftCheckCodes.ForbiddenTerm => "Take out the words you ruled out.",
        DraftCheckCodes.RequiredTerm => "Use the words you asked for.",
        DraftCheckCodes.Arithmetic when !string.IsNullOrWhiteSpace(finding.Excerpt) =>
            string.Format(CultureInfo.InvariantCulture, ShownCalculationFormat, ShownQuote(finding.Excerpt)),
        _ => "Fix what an automatic check found.",
    };

    private static string ShownQuote(string? value)
    {
        var line = OneLine(value);
        return line.Length <= MaxShownQuoteChars ? line : line[..(MaxShownQuoteChars - 1)].TrimEnd() + "…";
    }

    private static PlanChange Verify(ReviewFinding finding) =>
        new(Statement(finding), finding.Excerpt, [finding.Id], true, PlanChangeKinds.Verify);

    private static string Statement(ReviewFinding finding) =>
        string.IsNullOrWhiteSpace(finding.Missing) ? OneLine(finding.Problem) : $"{OneLine(finding.Problem)} Missing: {OneLine(finding.Missing)}";

    private static string FactSentence(ReviewFinding finding, bool forbidPlaceholders)
    {
        var quote = Quoted(finding.Excerpt);
        if (finding.CheckPoint)
            return string.Format(CultureInfo.InvariantCulture, forbidPlaceholders ? CheckPointNoPlaceholderFormat : CheckPointFormat, quote);

        var second = Quoted(finding.Excerpt2);
        var sentence = finding.Code switch
        {
            FactFindingMetadata.InstructionCode when second.Length > 0 =>
                string.Format(CultureInfo.InvariantCulture, InstructionFormat, second, quote),
            FactFindingMetadata.SupersededCode when second.Length > 0 =>
                string.Format(CultureInfo.InvariantCulture, SupersededFormat, quote, second),
            _ => string.Format(CultureInfo.InvariantCulture,
                forbidPlaceholders ? UnsupportedNoPlaceholderFormat : UnsupportedFormat, quote),
        };

        var why = OneLine(finding.Problem);
        if (why.Length > MaxReasonChars)
            why = why[..(MaxReasonChars - 1)].TrimEnd() + "…";
        return why.Length == 0 ? sentence : sentence + string.Format(CultureInfo.InvariantCulture, ReasonFormat, why);
    }

    private static string Quoted(string? value) => OneLine(value).Replace('"', '\'');

    private static string OneLine(string? value) =>
        WriterNotesFormat.Defuse(string.Join(' ', (value ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)));
}
