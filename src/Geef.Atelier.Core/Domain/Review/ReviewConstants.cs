namespace Geef.Atelier.Core.Domain.Review;

/// <summary>Names of the structured-output tools of the new model roles; each is also the schema name of its request.</summary>
public static class ReviewToolNames
{
    /// <summary>Tool of the strategy advisor.</summary>
    public const string ReviewRubric = "review_rubric";

    /// <summary>Tool of the requirements review.</summary>
    public const string CheckRequirements = "check_requirements";

    /// <summary>Tool of the critical first reader.</summary>
    public const string ReadAsRecipient = "read_as_recipient";

    /// <summary>Tool of the iteration advisor.</summary>
    public const string PlanRevision = "plan_revision";

    /// <summary>Tool of the fidelity comparison.</summary>
    public const string CompareEdit = "compare_edit";
}

/// <summary>Stored value of the decision about an iteration (<c>Iterations.Decision</c>, report rounds, the round-decided event).</summary>
public static class IterationDecisionCodes
{
    /// <summary>The first version, which is the first best version.</summary>
    public const string First = "first";

    /// <summary>A revision that became the best version.</summary>
    public const string Accepted = "accepted";

    /// <summary>A revision that was not adopted.</summary>
    public const string Rejected = "rejected";

    /// <summary>A revision that gets a targeted repair.</summary>
    public const string Repair = "repair";

    /// <summary>A revision that left the text word for word.</summary>
    public const string Unchanged = "unchanged";

    /// <summary>A revision that could not be checked again.</summary>
    public const string Unconfirmed = "unconfirmed";

    /// <summary>A style edit that was used in full.</summary>
    public const string StyleApplied = "style_applied";

    /// <summary>A style edit that was used in part.</summary>
    public const string StylePartly = "style_partly";

    /// <summary>A style edit that returned the text unchanged.</summary>
    public const string StyleNoChange = "style_no_change";

    /// <summary>A style edit that was not used.</summary>
    public const string StyleNotUsed = "style_not_used";

    /// <summary>The stored value of <paramref name="decision"/>.</summary>
    public static string ToCode(this RoundDecision decision) => decision switch
    {
        RoundDecision.First => First,
        RoundDecision.Accepted => Accepted,
        RoundDecision.Rejected => Rejected,
        RoundDecision.Repair => Repair,
        RoundDecision.Unchanged => Unchanged,
        RoundDecision.Unconfirmed => Unconfirmed,
        _ => throw new ArgumentOutOfRangeException(nameof(decision), decision, "Unknown round decision."),
    };
}

/// <summary>Values of <see cref="CriterionVerdict.Verdict"/> and of the verdict of a criterion in the report.</summary>
public static class CriterionVerdictValues
{
    /// <summary>The text does it.</summary>
    public const string Met = "met";

    /// <summary>The checked text did it; the passage that showed it did not survive the style edit. Only after the style edit.</summary>
    public const string MetBeforeEdit = "met_before_edit";

    /// <summary>The text does not do it.</summary>
    public const string Violated = "violated";

    /// <summary>The text does not let the reviewer decide.</summary>
    public const string Unclear = "unclear";

    /// <summary>No usable verdict.</summary>
    public const string NotJudged = "not_judged";
}

/// <summary>Where a criterion of the rubric comes from (<see cref="ReviewCriterion.Source"/>).</summary>
public static class CriterionSources
{
    /// <summary>Proposed by the strategy advisor.</summary>
    public const string Advisor = "advisor";

    /// <summary>Added from an <c>extra</c> entry of the requirements review.</summary>
    public const string Reviewer = "reviewer";

    /// <summary>Set by the code (the two criteria of a run that changes an earlier version).</summary>
    public const string Code = "code";
}

/// <summary>
/// Keys of <c>Finding.Metadata</c> written for findings of a run with review rounds, besides <c>code</c> and <c>quote</c>
/// (<see cref="FactCheck.FactFindingMetadata"/>). The persistence reads <see cref="Criterion"/> and <see cref="Disposition"/>.
/// </summary>
public static class ReviewFindingMetadata
{
    /// <summary>Id of the criterion the finding is about, such as <c>C2</c>.</summary>
    public const string Criterion = "criterion";

    /// <summary>Name of the <see cref="FindingDisposition"/> value.</summary>
    public const string Disposition = "disposition";

    /// <summary>Name of the <see cref="FindingImpact"/> value.</summary>
    public const string Impact = "impact";
}

/// <summary>Values of <see cref="PlanChange.Kind"/>.</summary>
public static class PlanChangeKinds
{
    /// <summary>A change the editor planned.</summary>
    public const string Change = "change";

    /// <summary>The writer checks first and changes only when needed.</summary>
    public const string Verify = "verify";

    /// <summary>A point set by the code that cannot be dropped.</summary>
    public const string Fixed = "fixed";

    /// <summary>A fact-check passage the writer checks against the material.</summary>
    public const string Checkpoint = "checkpoint";
}

/// <summary>Values of <see cref="PlanDiscard.ReasonKind"/>.</summary>
public static class PlanDiscardReasons
{
    /// <summary>The editor judged the change not worth making.</summary>
    public const string NotWorthAChange = "not_worth_a_change";

    /// <summary>The point lost against a more important one.</summary>
    public const string Outranked = "outranked";

    /// <summary>Set by the code for a point the editor did not mention.</summary>
    public const string NotAddressed = "not_addressed";
}

/// <summary>Values of <see cref="RevisionPlan.Length"/>.</summary>
public static class PlanLengths
{
    /// <summary>The revision should be shorter.</summary>
    public const string Shorter = "shorter";

    /// <summary>The revision should keep about the same length.</summary>
    public const string Same = "same";

    /// <summary>The revision may be longer.</summary>
    public const string Longer = "longer";
}
