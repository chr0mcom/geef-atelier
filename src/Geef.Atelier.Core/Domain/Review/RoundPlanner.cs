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
    /// <summary>What happens after the iteration described by <paramref name="state"/>.</summary>
    public static RoundPlan Decide(RoundState state, ReviewOptions review, StylePassOptions style, DirectOptions direct) =>
        throw new NotImplementedException();

    /// <summary>Longest duration of one more revision: editor, writer and recheck.</summary>
    public static TimeSpan RevisionAllowance(ReviewOptions review, DirectOptions direct) => throw new NotImplementedException();

    /// <summary>Time kept free for the style edit of a best version of <paramref name="championChars"/> characters.</summary>
    public static TimeSpan StyleReserve(int championChars, ReviewOptions review, StylePassOptions style) =>
        throw new NotImplementedException();

    /// <summary>Longest duration a run can reach with these options.</summary>
    public static TimeSpan LongestRun(ReviewOptions review, StylePassOptions style, DirectOptions direct) =>
        throw new NotImplementedException();
}

/// <summary>Whether a run with review rounds converged.</summary>
public static class OutcomeRule
{
    /// <summary>True only when nothing blocking or unjudged is open on the delivered version and enough reviewers answered.</summary>
    public static bool IsConverged(IReadOnlyList<ReviewFinding> openOnDelivered, IReadOnlyList<CriterionVerdict> verdicts,
        IReadOnlySet<FindingSource> answeredFirstRound, IReadOnlySet<FindingSource> answeredDeliveredRound) =>
        throw new NotImplementedException();
}
