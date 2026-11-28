using Geef.Atelier.Core.Configuration;
using Geef.Atelier.Core.Domain.Review.Style;

namespace Geef.Atelier.Core.Domain.Review;

/// <summary>
/// The state of a run after an iteration, as the planner sees it. <see cref="ChampionChars"/> is the length of the best version, from
/// which the reserve for the style edit follows; <see cref="Style"/> is set after a style round.
/// </summary>
public sealed record RoundState(int Iterations, int VersionsWritten, RoundDecision Last, int RejectionsInARow,
    bool OpenBlocking, bool UntriedCheckPoints, bool HintsWorthARound, bool RevisionFailed,
    int ModelCalls, long InputChars, TimeSpan Elapsed, StyleRoundState? Style, bool StylePassEnabled, int ChampionChars);

/// <summary>What happens next, and why the revision loop ended when it did.</summary>
public sealed record RoundPlan(NextStep Next, ReviewStopReason? Stop);

/// <summary>The stop rules of the revision loop and the time budget.</summary>
public static class RoundPlanner
{
    /// <summary>Iterations beyond <see cref="ReviewOptions.MaxVersions"/> after which a run ends whatever its state.</summary>
    public const int EmergencyMargin = 3;

    /// <summary>Model calls of one more revision: editor, writer and the three model reviewers.</summary>
    public const int CallsPerRevision = 5;

    /// <summary>Rejections in a row after which no further revision is planned.</summary>
    public const int MaxRejectionsInARow = 2;

    /// <summary>
    /// What happens after the iteration described by <paramref name="state"/>. When the next step is the style edit and the style
    /// edit does not run (<see cref="RoundState.StylePassEnabled"/>), the run is done.
    /// </summary>
    public static RoundPlan Decide(RoundState state, ReviewOptions review, StylePassOptions style, DirectOptions direct)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(review);
        ArgumentNullException.ThrowIfNull(style);
        ArgumentNullException.ThrowIfNull(direct);

        if (state.Iterations >= review.MaxVersions + EmergencyMargin)
            return new RoundPlan(NextStep.Finish, state.Style is null ? ReviewStopReason.Budget : null);

        if (state.Style is { } styleRound)
            return new RoundPlan(StyleOutcomeRule.Decide(styleRound).Retry ? NextStep.StyleRetry : NextStep.Finish, null);

        if (state.Last == RoundDecision.Repair && state.VersionsWritten < review.MaxVersions)
            return IfItFits(NextStep.Repair, state, review, style, direct);
        if (state.VersionsWritten >= review.MaxVersions)
            return End(state, ReviewStopReason.MaxVersions);
        if (state.RevisionFailed)
            return End(state, ReviewStopReason.RevisionFailed);
        if (state.Last == RoundDecision.Unconfirmed)
            return End(state, ReviewStopReason.ReviewersUnavailable);
        if (state.RejectionsInARow >= MaxRejectionsInARow)
            return End(state, ReviewStopReason.NoProgress);
        if (state.OpenBlocking || state.UntriedCheckPoints || state.VersionsWritten == 1 && state.HintsWorthARound)
            return IfItFits(NextStep.Revise, state, review, style, direct);
        return End(state, ReviewStopReason.Clean);
    }

    /// <summary>Longest duration of one more revision: editor, writer and recheck.</summary>
    public static TimeSpan RevisionAllowance(ReviewOptions review, DirectOptions direct)
    {
        ArgumentNullException.ThrowIfNull(review);
        ArgumentNullException.ThrowIfNull(direct);
        return RoleMaximum(review) + review.WriterRevisionTimeLimit + CheckRoundMaximum(review, direct);
    }

    /// <summary>Time kept free for the style edit of a best version of <paramref name="championChars"/> characters.</summary>
    public static TimeSpan StyleReserve(int championChars, ReviewOptions review, StylePassOptions style)
    {
        ArgumentNullException.ThrowIfNull(review);
        ArgumentNullException.ThrowIfNull(style);
        return Min(style.TotalTimeLimit, StyleSplitter.CallLimit(championChars, style) + RoleMaximum(review));
    }

    /// <summary>
    /// Longest duration a run can reach with these options. The first round (advisor, first draft, checks) always runs in full. A
    /// revision starts only when it ends before the run limit minus the style reserve, and the style edit takes at most its own limit
    /// and never more than what is left of the run limit.
    /// </summary>
    public static TimeSpan LongestRun(ReviewOptions review, StylePassOptions style, DirectOptions direct)
    {
        ArgumentNullException.ThrowIfNull(review);
        ArgumentNullException.ThrowIfNull(style);
        ArgumentNullException.ThrowIfNull(direct);

        var opening = review.AdvisorTimeout + review.AdvisorFallbackTimeout + review.WriterTimeLimit + CheckRoundMaximum(review, direct);
        var longest = Max(opening, Min(opening + style.TotalTimeLimit, review.RunTimeLimit));

        var shortestReserve = StyleReserve(0, review, style);
        var latestRevisionEnd = review.RunTimeLimit - shortestReserve;
        if (latestRevisionEnd >= RevisionAllowance(review, direct))
            longest = Max(longest, Min(latestRevisionEnd + style.TotalTimeLimit, review.RunTimeLimit));
        return longest;
    }

    private static RoundPlan IfItFits(NextStep next, RoundState state, ReviewOptions review, StylePassOptions style, DirectOptions direct) =>
        FitsAnotherRevision(state, review, style, direct) ? new RoundPlan(next, null) : End(state, ReviewStopReason.Budget);

    private static bool FitsAnotherRevision(RoundState state, ReviewOptions review, StylePassOptions style, DirectOptions direct)
    {
        if (state.ModelCalls + CallsPerRevision > review.MaxModelCalls - ReviewOptions.StyleCallReserve)
            return false;
        var perRound = state.InputChars / Math.Max(1, state.Iterations);
        if (state.InputChars + perRound > review.MaxInputCharsPerRun)
            return false;
        return state.Elapsed + RevisionAllowance(review, direct)
            <= review.RunTimeLimit - StyleReserve(state.ChampionChars, review, style);
    }

    private static RoundPlan End(RoundState state, ReviewStopReason reason) =>
        new(state.StylePassEnabled ? NextStep.StylePass : NextStep.Finish, reason);

    private static TimeSpan RoleMaximum(ReviewOptions review) => review.RoleTimeout + review.RoleFallbackTimeout;

    private static TimeSpan CheckRoundMaximum(ReviewOptions review, DirectOptions direct)
    {
        var facts = direct.FactCheckTimeout + (direct.FactCheckFallbackModel ? direct.FactCheckFallbackTimeout : TimeSpan.Zero);
        return Max(facts + RoleMaximum(review), RoleMaximum(review));
    }

    private static TimeSpan Min(TimeSpan left, TimeSpan right) => left < right ? left : right;

    private static TimeSpan Max(TimeSpan left, TimeSpan right) => left > right ? left : right;
}

/// <summary>Whether a run with review rounds converged.</summary>
public static class OutcomeRule
{
    private const int RequiredModelReviewers = 2;

    /// <summary>
    /// True only when nothing blocking or unjudged is open on the delivered version and enough reviewers answered, in the first round
    /// and for the delivered version. With <paramref name="rubric"/> only a criterion asked for counts as unjudged; without it every
    /// verdict <c>not_judged</c> does.
    /// </summary>
    public static bool IsConverged(IReadOnlyList<ReviewFinding> openOnDelivered, IReadOnlyList<CriterionVerdict> verdicts,
        IReadOnlySet<FindingSource> answeredFirstRound, IReadOnlySet<FindingSource> answeredDeliveredRound,
        ReviewRubric? rubric = null)
    {
        ArgumentNullException.ThrowIfNull(openOnDelivered);
        ArgumentNullException.ThrowIfNull(verdicts);
        ArgumentNullException.ThrowIfNull(answeredFirstRound);
        ArgumentNullException.ThrowIfNull(answeredDeliveredRound);

        if (openOnDelivered.Any(f => f.Disposition == FindingDisposition.Blocking))
            return false;

        var asked = rubric?.Criteria.Where(c => c.Kind == CriterionKind.Explicit).Select(c => c.Id).ToList();
        if (asked is null
            ? verdicts.Any(v => v.Verdict == CriterionVerdictValues.NotJudged)
            : asked.Any(id => verdicts.FirstOrDefault(v => v.CriterionId == id) is null or { Verdict: CriterionVerdictValues.NotJudged }))
            return false;

        return Enough(answeredFirstRound) && Enough(answeredDeliveredRound);
    }

    private static bool Enough(IReadOnlySet<FindingSource> answered) =>
        answered.Contains(FindingSource.Requirements)
        && answered.Count(s => s is FindingSource.Facts or FindingSource.Requirements or FindingSource.Reader) >= RequiredModelReviewers;
}
