namespace Geef.Atelier.Core.Domain.Review;

/// <summary>
/// One change of a revision plan; <see cref="Kind"/> is one of <see cref="PlanChangeKinds"/>. <see cref="Because"/> are the ids of
/// the findings the change answers; the code lists them for the points it sets itself too.
/// </summary>
public sealed record PlanChange(string Do, string? Where, IReadOnlyList<string> Because, bool Must, string Kind);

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
    /// <summary>The proposal of the iteration advisor with the fixed points, the caps and the completeness rules applied.</summary>
    public static RevisionPlan Complete(ProposedPlan proposed, IReadOnlyList<ReviewFinding> given, bool forbidPlaceholders) =>
        throw new NotImplementedException();

    /// <summary>The substitute plan when the iteration advisor failed: fixed points and blocking findings only.</summary>
    public static RevisionPlan FromBlockingOnly(IReadOnlyList<ReviewFinding> given, bool forbidPlaceholders) =>
        throw new NotImplementedException();

    /// <summary>The plan of a targeted repair: only what the new version made worse.</summary>
    public static RevisionPlan ForRepair(RecheckResult regressions, bool forbidPlaceholders) => throw new NotImplementedException();
}
