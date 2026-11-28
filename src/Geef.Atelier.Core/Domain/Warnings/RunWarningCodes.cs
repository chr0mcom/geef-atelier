namespace Geef.Atelier.Core.Domain.Warnings;

/// <summary>Stable machine-readable codes of <see cref="RunWarningEntity"/> rows, exposed to MCP clients.</summary>
public static class RunWarningCodes
{
    /// <summary>A reviewer could not complete its check in a round and was left out of the verdict.</summary>
    public const string ReviewerFailed = "review.reviewer_failed";

    /// <summary>The model matrix could not assign the planned model to an actor; another one was used.</summary>
    public const string ModelAssignment = "model.assignment";

    /// <summary>The AI gateway answered from another service than requested (failover); model plurality may not hold.</summary>
    public const string LlmFailover = "llm.failover";



    /// <summary>The run finished, but its status or final text could not be stored; it was recorded as failed.</summary>
    public const string ResultNotSaved = "run.result_not_saved";

    /// <summary>
    /// The service was restarted while the finishing steps ran; the outcome was recorded on the next start and the
    /// result may be incomplete.
    /// </summary>
    public const string RestartedWhileFinishing = "run.restarted_while_finishing";

    /// <summary>The intake could not prepare questions; writing started with the request as written (<see cref="IntakeWarningMessages.Failed"/>).</summary>
    public const string IntakeFailed = "intake.failed";

    /// <summary>Nobody answered the questions in time; writing started with the assumptions (<see cref="IntakeWarningMessages.Unanswered"/>).</summary>
    public const string IntakeUnanswered = "intake.unanswered";

    /// <summary>The block with the writer's assumptions could not be read (<see cref="WriterNotesWarningMessages.Unreadable"/>).</summary>
    public const string WriterNotesUnreadable = "writer.notes_unreadable";

    /// <summary>Looking things up on the web failed; the text was written without it (message <c>OrderResearchLines.Failed</c>).</summary>
    public const string ResearchFailed = "grounding.research_failed";

    /// <summary>The strategy advisor failed (<see cref="ReviewWarningMessages.PlanFailed"/>).</summary>
    public const string AdvisorPlanFailed = "advisor.plan_failed";

    /// <summary>The iteration advisor failed (<see cref="ReviewWarningMessages.EditFailed"/>).</summary>
    public const string AdvisorEditFailed = "advisor.edit_failed";

    /// <summary>A revision could not be written (<see cref="ReviewWarningMessages.RevisionFailed"/>).</summary>
    public const string RevisionFailed = "review.revision_failed";

    /// <summary>A revision could not be checked again (<see cref="ReviewWarningMessages.NotRechecked"/>).</summary>
    public const string NotRechecked = "review.not_rechecked";

    /// <summary>Not all checks could be carried out (<see cref="ReviewWarningMessages.NotFullyChecked"/>).</summary>
    public const string NotFullyChecked = "review.not_fully_checked";

    /// <summary>The style edit could not be done (<see cref="ReviewWarningMessages.StyleNotApplied"/>).</summary>
    public const string StyleNotApplied = "style.not_applied";

    /// <summary>The style edit broke a rule or changed the meaning and was not used (<see cref="ReviewWarningMessages.StyleRejected"/>).</summary>
    public const string StyleRejected = "style.rejected";

    /// <summary>The style edit was used in part (<see cref="ReviewWarningMessages.StylePartlyApplied"/>).</summary>
    public const string StylePartlyApplied = "style.partly_applied";

    /// <summary>The style edit could not be compared and was not used (<see cref="ReviewWarningMessages.StyleUnverified"/>).</summary>
    public const string StyleUnverified = "style.unverified";

    /// <summary>The style edit is not set up (<see cref="ReviewWarningMessages.StyleNotConfigured"/>).</summary>
    public const string StyleNotConfigured = "style.not_configured";

    /// <summary>The service of the style edit has no credit (<see cref="ReviewWarningMessages.StyleNoCredit"/>).</summary>
    public const string StyleNoCredit = "style.no_credit";

    /// <summary>The run stopped early and delivered the best version so far (<see cref="ReviewWarningMessages.StoppedEarly"/>).</summary>
    public const string StoppedEarly = "run.stopped_early";
}

/// <summary>Plain English messages of the warnings of the path with review rounds.</summary>
public static class ReviewWarningMessages
{
    /// <summary>Message of <see cref="RunWarningCodes.AdvisorPlanFailed"/>.</summary>
    public const string PlanFailed = "The planning step could not be completed, so the text was checked against the rules found in your request only.";

    /// <summary>Message of <see cref="RunWarningCodes.AdvisorEditFailed"/>.</summary>
    public const string EditFailed = "The editing step could not be completed, so only the clear problems were passed on to the writer.";

    /// <summary>Message of <see cref="RunWarningCodes.RevisionFailed"/>.</summary>
    public const string RevisionFailed = "A revision could not be written, so the best version so far was kept.";

    /// <summary>Message of <see cref="RunWarningCodes.NotRechecked"/>.</summary>
    public const string NotRechecked = "A revision could not be checked again, so the last fully checked version was delivered.";

    /// <summary>Message of <see cref="RunWarningCodes.NotFullyChecked"/>.</summary>
    public const string NotFullyChecked = "Not all checks could be carried out for this text.";

    /// <summary>Message of <see cref="RunWarningCodes.StyleNotApplied"/>.</summary>
    public const string StyleNotApplied = "The final style edit could not be done. You received the checked text without it.";

    /// <summary>Message of <see cref="RunWarningCodes.StyleRejected"/>.</summary>
    public const string StyleRejected = "The final style edit did not keep to your rules or changed what the text says, so it was not used. You received the checked text without it.";

    /// <summary>Message of <see cref="RunWarningCodes.StylePartlyApplied"/>.</summary>
    public const string StylePartlyApplied = "The final style edit was used for part of your text only; the rest is the checked text as it was.";

    /// <summary>Message of <see cref="RunWarningCodes.StyleUnverified"/>.</summary>
    public const string StyleUnverified = "The final style edit could not be compared with the checked text, so it was not used.";

    /// <summary>Message of <see cref="RunWarningCodes.StyleNotConfigured"/>.</summary>
    public const string StyleNotConfigured = "The final style edit is not set up on this server, so it was not done.";

    /// <summary>Message of <see cref="RunWarningCodes.StyleNoCredit"/>.</summary>
    public const string StyleNoCredit = "The final style edit could not be done because the service for it has no credit left on this server. You received the checked text without it.";

    /// <summary>Message of <see cref="RunWarningCodes.StoppedEarly"/>.</summary>
    public const string StoppedEarly = "The task stopped early. You received the best version written so far; it did not get the final style edit.";
}

/// <summary>Plain English messages of the warnings about the writer's notes.</summary>
public static class WriterNotesWarningMessages
{
    /// <summary>Message of <see cref="RunWarningCodes.WriterNotesUnreadable"/>.</summary>
    public const string Unreadable = "The list of assumptions could not be read, so it is not shown.";
}

/// <summary>Plain English messages of the intake warnings.</summary>
public static class IntakeWarningMessages
{
    /// <summary>Message of <see cref="RunWarningCodes.IntakeFailed"/>.</summary>
    public const string Failed = "Questions could not be prepared for this order, so writing started with your request as written.";

    /// <summary>Message of <see cref="RunWarningCodes.IntakeUnanswered"/>.</summary>
    public const string Unanswered = "There were no answers in time, so writing started with the assumptions shown.";
}

/// <summary>Values of <see cref="RunWarningEntity.Source"/>: the part of the system that reported the warning.</summary>
public static class RunWarningSources
{
    /// <summary>The grounding step of the direct path (looking things up on the web).</summary>
    public const string Grounding = "grounding";

    /// <summary>The review step (reviewers checking a draft).</summary>
    public const string Review = "review";

    /// <summary>The model matrix that assigns models to actors when a run is submitted.</summary>
    public const string ModelAssignment = "model-assignment";

    /// <summary>The LLM client (gateway failover).</summary>
    public const string Llm = "llm";

    /// <summary>The orchestrator that stores the result of a run.</summary>
    public const string Run = "run";

    /// <summary>The intake that clarifies an order before its first run.</summary>
    public const string Intake = "intake";

    /// <summary>The advisors of the path with review rounds.</summary>
    public const string Advisor = "advisor";

    /// <summary>The final style edit.</summary>
    public const string Style = "style";
}
