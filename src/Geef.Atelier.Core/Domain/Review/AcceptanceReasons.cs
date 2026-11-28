using System.Globalization;
using Geef.Atelier.Core.Domain.Checks;

namespace Geef.Atelier.Core.Domain.Review;

/// <summary>What the reasons of a decision about a recheck are told from.</summary>
internal sealed record AcceptanceFacts(RoundDecision Decision, (int Before, int After)? LostWords,
    IReadOnlyList<FindingSource> MissingChecks, IReadOnlyList<string> RegressedChecks, int BrokenCriteria, int Resolved,
    int ScoreBefore, int ScoreAfter, (int Before, int After)? FactPoints, int NewSerious, int Unknown);

/// <summary>
/// The reasons of a decision of <see cref="AcceptanceRule"/> in plain English for the person who ordered the text: no codes, no
/// internal names, and singular and plural told apart.
/// </summary>
internal static class AcceptanceReasons
{
    internal const string Unchanged = "The revision left the text as it was.";

    private const string LostFormat = "The new draft cut much of the text although nothing asked for that ({0} words before, {1} now).";
    private const string NoFactCheck = "The fact check gave no answer about the new draft, so the two drafts could not be compared fairly.";
    private const string NoRequirementsCheck =
        "The check of your request gave no answer about the new draft, so the two drafts could not be compared fairly.";
    private const string RegressedFormat = "The new draft does worse than the best draft so far on an automatic check: {0}.";
    private const string BrokenOne = "The new draft no longer meets 1 point you asked for that the best draft so far met.";
    private const string BrokenFormat = "The new draft no longer meets {0} points you asked for that the best draft so far met.";
    private const string ResolvedNone = "No earlier point was fixed.";
    private const string ResolvedOne = "1 earlier point was fixed, or the passage it was about is gone.";
    private const string ResolvedFormat = "{0} earlier points were fixed, or the passages they were about are gone.";
    private const string ScoreFormat =
        "Score of open problems (lower is better): {0} for the best draft so far, {1} for the new one. A point you asked for that is not met, or a failed automatic check, counts {2}; another problem that has to be fixed counts {3}; a passage the fact check flagged counts {4}.";
    private const string FactPointsFormat = "Passages the fact check flagged: {0} in the best draft so far, {1} in the new one.";
    private const string NewSeriousOne = "The rewritten passages have 1 new serious problem.";
    private const string NewSeriousFormat = "The rewritten passages have {0} new serious problems.";
    private const string TooManyFactsFormat =
        "The new draft has more than {0} additional passages the fact check flagged, so it cannot be used as it is, whatever its score.";
    private const string UnknownOne = "1 earlier point could not be checked again.";
    private const string UnknownFormat = "{0} earlier points could not be checked again.";

    public static IReadOnlyList<string> Of(AcceptanceFacts facts)
    {
        var reasons = new List<string>();
        if (facts.LostWords is { } words)
            reasons.Add(Format(LostFormat, words.Before.ToString("N0", CultureInfo.InvariantCulture),
                words.After.ToString("N0", CultureInfo.InvariantCulture)));
        reasons.AddRange(facts.MissingChecks.Select(s => s == FindingSource.Facts ? NoFactCheck : NoRequirementsCheck));
        if (facts.RegressedChecks.Count > 0)
            reasons.Add(Format(RegressedFormat, string.Join(", ", facts.RegressedChecks.Select(CheckName).Distinct(StringComparer.Ordinal))));
        if (facts.BrokenCriteria > 0)
            reasons.Add(Counted(facts.BrokenCriteria, BrokenOne, BrokenFormat));
        reasons.Add(facts.Resolved == 0 ? ResolvedNone : Counted(facts.Resolved, ResolvedOne, ResolvedFormat));
        reasons.Add(Format(ScoreFormat, facts.ScoreBefore, facts.ScoreAfter, AcceptanceRule.UnmetWeight, AcceptanceRule.BlockingWeight,
            AcceptanceRule.FactWeight));
        if (facts.FactPoints is { } points && (points.Before > 0 || points.After > 0))
            reasons.Add(Format(FactPointsFormat, points.Before, points.After));
        if (facts.FactPoints is { } flagged && flagged.After > flagged.Before + AcceptanceRule.MaxAdditionalFactPoints
            && facts.ScoreAfter < facts.ScoreBefore)
            reasons.Add(Format(TooManyFactsFormat, AcceptanceRule.MaxAdditionalFactPoints));
        if (facts.NewSerious > 0)
            reasons.Add(Counted(facts.NewSerious, NewSeriousOne, NewSeriousFormat));
        if (facts.Unknown > 0)
            reasons.Add(Counted(facts.Unknown, UnknownOne, UnknownFormat));
        return reasons;
    }

    private static string CheckName(string code) => code switch
    {
        DraftCheckCodes.Empty => "the text is not empty",
        DraftCheckCodes.Preamble => "no remark before the text",
        DraftCheckCodes.Length or DraftCheckCodes.DerivedLength => "length",
        DraftCheckCodes.Language => "language",
        DraftCheckCodes.Placeholders => "placeholders",
        DraftCheckCodes.Lists => "no lists",
        DraftCheckCodes.Headings => "no headings",
        DraftCheckCodes.Emojis => "no emojis",
        DraftCheckCodes.ForbiddenTerm => "words you ruled out",
        DraftCheckCodes.RequiredTerm => "words you asked for",
        DraftCheckCodes.Arithmetic => "calculations",
        _ => "another rule of your request",
    };

    private static string Counted(int count, string one, string many) => count == 1 ? one : Format(many, count);

    private static string Format(string format, params object[] values) => string.Format(CultureInfo.InvariantCulture, format, values);
}
