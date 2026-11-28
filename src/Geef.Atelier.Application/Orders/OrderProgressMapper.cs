using System.Globalization;
using Geef.Atelier.Core.Domain.Intake;
using Geef.Atelier.Core.Domain.Orders;
using Geef.Atelier.Core.Domain.Review;
using Geef.Atelier.Core.Persistence.Orders;

namespace Geef.Atelier.Application.Orders;

/// <summary>What the progress display needs to know about the intake of an order (stage 2).</summary>
public sealed record OrderIntakeProgress(
    OrderState State,
    IntakeOutcome? Outcome,
    DateTimeOffset? StartedAt,
    DateTimeOffset? FinishedAt,
    DateTimeOffset? QuestionsAskedAt,
    DateTimeOffset? AnsweredAt);

/// <summary>
/// What is known about the review rounds of the current run besides its events: that it goes through them (also before the first
/// event), that it only catches up the final style edit, whether that edit is switched on, and, once there is a report, what became
/// of it; <see cref="PlanFailed"/> says that the planning step could not be completed.
/// </summary>
public sealed record OrderReviewProgress(bool Reviewed, bool CatchUpOnly = false, bool StyleExpected = true,
    StylePassState? StyleState = null, bool PlanFailed = false);

/// <summary>Maps the display state and the pipeline events of the current run to plain-English progress steps.</summary>
public static class OrderProgressMapper
{
    public const string UnderstandKey = "understand";
    public const string AnswersKey = "answers";
    public const string FilesKey = "files";
    public const string WriteKey = "write";
    public const string CheckKey = "check";
    public const string FixKey = "fix";
    public const string DoneKey = "done";
    public const string PlanKey = "plan";
    public const string ImproveKey = "improve";
    public const string RecheckKey = "recheck";
    public const string PolishKey = "polish";
    public const string VerifyKey = "verify";

    public const string PlanLabel = "Planning the text";
    public const string WriteLabel = "Writing";
    public const string CheckLabel = "Checking";
    public const string ImproveLabel = "Improving the text";
    public const string RecheckLabel = "Checking again";
    public const string PolishLabel = "Final style edit";
    public const string PolishAgainLabel = "Final style edit, second try";
    public const string VerifyLabel = "Final check";

    /// <summary>Label of a step that happens another time; <c>{0}</c> is its label, <c>{1}</c> the time.</summary>
    public const string AgainFormat = "{0} (time {1})";

    public const string NoteNotDone = "not done";
    public const string NoteNotCompleted = "could not be completed";
    public const string NoteNotUsed = "not used";
    public const string NoteUsedInPart = "used in part";
    public const string NoteNoChange = "no change";

    public const string GroundingStarted = "GroundingStartedEvent";
    public const string GroundingCompleted = "GroundingCompletedEvent";
    public const string ExecutionStarted = "ExecutionStartedEvent";
    public const string ExecutionCompleted = "ExecutionCompletedEvent";
    public const string EvaluationApproved = "EvaluationApprovedEvent";
    public const string EvaluationRejected = "EvaluationRejectedEvent";
    public const string PipelineStarted = "PipelineStartedEvent";
    public const string AdvisorStarted = "AdvisorConsultationStartedEvent";
    public const string RevisionRoundStarted = "RevisionRoundStartedEvent";
    public const string StyleRoundStarted = "StyleRoundStartedEvent";
    public const string RoundDecided = "RoundDecidedEvent";

    /// <summary>
    /// Builds the steps of the progress display: <c>files</c> (only with sources), <c>write</c>, <c>check</c>,
    /// <c>fix</c> (only when a second iteration began), <c>done</c>. Clarified orders (<paramref name="intake"/> given) start with <c>understand</c> and, when
    /// questions were asked, <c>answers</c>. The elapsed time counts from <paramref name="versionStartedAt"/> when it is given (a run that
    /// changes an earlier version counts from its own start, not from the order), otherwise from <paramref name="orderCreatedAt"/>.
    /// A run with review rounds (<paramref name="review"/>, or one whose events show a round of them) gets the steps <c>files</c>,
    /// <c>plan</c>, <c>write</c>, <c>check</c>, then <c>improve</c> and <c>recheck</c> for every revision, <c>polish</c> and
    /// <c>verify</c> for every final style edit, and <c>done</c>. Steps that may never happen (a revision) are only shown once they
    /// start; the final style edit is shown from the start while it is switched on. A run that only catches up the style edit has no
    /// planning, writing or checking step.
    /// </summary>
    public static OrderProgress Map(OrderDisplay display, bool hasSources, IReadOnlyList<RunEventRow> events, DateTimeOffset orderCreatedAt, DateTimeOffset? finishedAt, DateTimeOffset now, OrderIntakeProgress? intake = null, DateTimeOffset? versionStartedAt = null, OrderReviewProgress? review = null)
    {
        ArgumentNullException.ThrowIfNull(display);
        ArgumentNullException.ThrowIfNull(events);

        var ordered = events.OrderBy(e => e.At).ToList();
        var reviewed = review?.Reviewed == true || ordered.Any(e => e.EventType is RevisionRoundStarted or StyleRoundStarted);
        var facts = review ?? new OrderReviewProgress(reviewed);
        var steps = reviewed ? ReviewedSteps(hasSources, ordered, facts) : DirectSteps(hasSources, ordered);

        steps.Add(new StepDraft(DoneKey, "Done"));
        Finish(steps, display, finishedAt);
        if (reviewed)
            Annotate(steps, display, facts);

        var elapsed = (finishedAt ?? now) - (versionStartedAt ?? orderCreatedAt);
        if (elapsed < TimeSpan.Zero)
            elapsed = TimeSpan.Zero;

        var result = IntakeSteps(intake, display, orderCreatedAt)
            .Concat(steps.Select(s => new OrderStep(s.Key, s.Label, s.Status, s.StartedAt, s.EndedAt, s.Note)))
            .ToList();
        return new OrderProgress(result, CurrentLabel(result, display), elapsed, reviewed, reviewed && facts.CatchUpOnly);
    }

    /// <summary>The intake facts of <paramref name="order"/> for <see cref="Map"/>; null when the order was never clarified.</summary>
    public static OrderIntakeProgress? ToIntakeProgress(this OrderEntity order)
    {
        ArgumentNullException.ThrowIfNull(order);
        return order.State is OrderState.Analyzing or OrderState.NeedsInput || order.IntakeOutcome is not null
            ? new OrderIntakeProgress(order.State, order.IntakeOutcome, order.IntakeStartedAt, order.IntakeFinishedAt, order.QuestionsAskedAt, order.AnsweredAt)
            : null;
    }

    private static IEnumerable<OrderStep> IntakeSteps(OrderIntakeProgress? intake, OrderDisplay display, DateTimeOffset orderCreatedAt)
    {
        if (intake is null)
            yield break;

        var stopped = display.State == OrderDisplayState.Stopped;
        var understandStatus = intake.State switch
        {
            OrderState.Analyzing => stopped ? OrderStepStatus.Skipped : OrderStepStatus.Active,
            _ when intake.Outcome is IntakeOutcome.Failed => OrderStepStatus.Skipped,
            _ when intake.Outcome is IntakeOutcome.Skipped && intake.QuestionsAskedAt is null => OrderStepStatus.Skipped,
            _ when stopped && intake.FinishedAt is null => OrderStepStatus.Skipped,
            _ => OrderStepStatus.Done,
        };
        var understandEnd = understandStatus == OrderStepStatus.Active ? null : intake.FinishedAt ?? intake.QuestionsAskedAt;
        yield return new OrderStep(UnderstandKey, "Reading your request", understandStatus, intake.StartedAt ?? orderCreatedAt, understandEnd);

        if (intake.QuestionsAskedAt is not { } asked)
            yield break;

        var answersStatus = intake.State switch
        {
            OrderState.NeedsInput => OrderStepStatus.Active,
            _ when intake.Outcome is IntakeOutcome.Answered => OrderStepStatus.Done,
            _ => OrderStepStatus.Skipped,
        };
        yield return new OrderStep(AnswersKey, "Your answers", answersStatus, asked, answersStatus == OrderStepStatus.Active ? null : intake.AnsweredAt);
    }

    private static List<StepDraft> DirectSteps(bool hasSources, List<RunEventRow> events)
    {
        var steps = new List<StepDraft>();
        if (hasSources)
            steps.Add(FilesStep(events));

        var write = new StepDraft(WriteKey, "Writing");
        var check = new StepDraft(CheckKey, "Checking");
        StepDraft? fix = null;

        foreach (var e in events)
        {
            var iteration = e.Iteration ?? 1;
            switch (e.EventType)
            {
                case ExecutionStarted when iteration <= 1:
                    write.Start(e.At);
                    break;
                case ExecutionCompleted when iteration <= 1:
                    write.End(e.At);
                    check.Start(e.At);
                    break;
                case EvaluationApproved or EvaluationRejected when iteration <= 1:
                    check.End(e.At);
                    break;
                case ExecutionStarted:
                    fix ??= new StepDraft(FixKey, "Fixing details");
                    fix.Start(e.At);
                    break;
                case EvaluationApproved or EvaluationRejected when fix is not null:
                    fix.End(e.At);
                    break;
            }
        }

        steps.Add(write);
        steps.Add(check);
        if (fix is not null)
            steps.Add(fix);
        return steps;
    }

    private static List<StepDraft> ReviewedSteps(bool hasSources, List<RunEventRow> events, OrderReviewProgress review)
    {
        var steps = new List<StepDraft>();
        if (hasSources)
            steps.Add(FilesStep(events));

        var catchUp = review.CatchUpOnly;
        var plan = new StepDraft(PlanKey, PlanLabel);
        var write = new StepDraft(WriteKey, WriteLabel);
        var check = new StepDraft(CheckKey, CheckLabel);
        if (!catchUp)
            steps.AddRange([plan, write, check]);

        var styled = events.Where(e => e.EventType == StyleRoundStarted && e.Iteration is not null).Select(e => e.Iteration!.Value).ToHashSet();
        var later = new Dictionary<int, (StepDraft Work, StepDraft Check)>();
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);

        (StepDraft Work, StepDraft Check) Round(int iteration)
        {
            if (later.TryGetValue(iteration, out var known))
                return known;
            var style = styled.Contains(iteration);
            var key = style ? PolishKey : ImproveKey;
            var time = counts[key] = counts.GetValueOrDefault(key) + 1;
            var pair = style
                ? (new StepDraft(PolishKey, time == 1 ? PolishLabel : PolishAgainLabel), new StepDraft(VerifyKey, Again(VerifyLabel, time)))
                : (new StepDraft(ImproveKey, Again(ImproveLabel, time)), new StepDraft(RecheckKey, Again(RecheckLabel, time)));
            return later[iteration] = pair;
        }

        void Begin(StepDraft step, DateTimeOffset at)
        {
            foreach (var running in steps.Where(s => s != step && s.Status == OrderStepStatus.Active && s.Key != FilesKey))
                running.End(at);
            if (!steps.Contains(step))
                steps.Add(step);
            step.Start(at);
        }

        foreach (var e in events)
        {
            var iteration = e.Iteration ?? 1;
            switch (e.EventType)
            {
                case AdvisorStarted when !catchUp && plan.Status == OrderStepStatus.Pending:
                    plan.Start(e.At);
                    break;
                case ExecutionStarted when iteration <= 1 && !catchUp:
                    if (plan.Status == OrderStepStatus.Active)
                        plan.End(e.At);
                    Begin(write, e.At);
                    break;
                case ExecutionCompleted when iteration <= 1 && !catchUp:
                    write.End(e.At);
                    Begin(check, e.At);
                    break;
                case RevisionRoundStarted when !styled.Contains(iteration):
                    Begin(Round(iteration).Work, e.At);
                    break;
                case ExecutionStarted when iteration > 1 && !styled.Contains(iteration):
                    var work = Round(iteration).Work;
                    if (work.Status != OrderStepStatus.Active)
                        Begin(work, e.At);
                    break;
                case StyleRoundStarted:
                    var styleRound = Round(iteration);
                    Begin(styleRound.Work, e.At);
                    if (!steps.Contains(styleRound.Check))
                        steps.Add(styleRound.Check);
                    break;
                case ExecutionCompleted when later.TryGetValue(iteration, out var written):
                    written.Work.End(e.At);
                    Begin(written.Check, e.At);
                    break;
                case EvaluationApproved or EvaluationRejected or RoundDecided when iteration <= 1:
                    if (check.Status == OrderStepStatus.Active)
                        check.End(e.At);
                    break;
                case EvaluationApproved or EvaluationRejected or RoundDecided when later.TryGetValue(iteration, out var decided):
                    if (decided.Check.Status == OrderStepStatus.Active)
                        decided.Check.End(e.At);
                    break;
            }
        }

        if (styled.Count == 0 && (catchUp || review.StyleExpected || review.StyleState is not null))
        {
            steps.Add(new StepDraft(PolishKey, PolishLabel));
            steps.Add(new StepDraft(VerifyKey, VerifyLabel));
        }

        return steps;
    }

    private static string Again(string label, int time) =>
        time <= 1 ? label : string.Format(CultureInfo.InvariantCulture, AgainFormat, label, time);

    private static void Annotate(List<StepDraft> steps, OrderDisplay display, OrderReviewProgress review)
    {
        foreach (var triedAgain in steps.Where(s => s.Key == PolishKey).SkipLast(1).Where(s => s.Status == OrderStepStatus.Done))
            triedAgain.Note = NoteNotUsed;
        if (!display.IsFinished)
            return;
        if (!steps.Any(s => s.Key == PolishKey && s.Status is OrderStepStatus.Done) && steps.FindIndex(s => s.Key == VerifyKey) is >= 0 and var verify)
            steps.RemoveAt(verify);
        foreach (var step in steps.Where(s => s.Status == OrderStepStatus.Skipped))
            step.Note = NoteNotDone;
        if (review.PlanFailed && steps.FirstOrDefault(s => s.Key == PlanKey) is { Status: OrderStepStatus.Done } plan)
            plan.Note = NoteNotCompleted;
        if (steps.LastOrDefault(s => s.Key == PolishKey && s.Status == OrderStepStatus.Done) is { } polish)
        {
            polish.Note = review.StyleState switch
            {
                StylePassState.NotApplied => NoteNotUsed,
                StylePassState.PartlyApplied => NoteUsedInPart,
                StylePassState.AppliedNoChange => NoteNoChange,
                _ => null,
            };
        }
    }

    private static StepDraft FilesStep(List<RunEventRow> events)
    {
        var files = new StepDraft(FilesKey, "Reading your files");
        foreach (var e in events)
        {
            if (e.EventType is GroundingStarted or PipelineStarted)
                files.Start(e.At);
            else if (e.EventType is GroundingCompleted or ExecutionStarted)
                files.End(e.At);
        }

        return files;
    }

    private static void Finish(List<StepDraft> steps, OrderDisplay display, DateTimeOffset? finishedAt)
    {
        switch (display.State)
        {
            case OrderDisplayState.Delivered or OrderDisplayState.DeliveredWithOpenPoints:
                foreach (var step in steps)
                {
                    if (step.Status == OrderStepStatus.Active)
                        step.End(finishedAt);
                    else if (step.Status == OrderStepStatus.Pending)
                        step.Status = step.Key == DoneKey ? OrderStepStatus.Done : OrderStepStatus.Skipped;
                }

                var done = steps[^1];
                done.StartedAt ??= finishedAt;
                done.EndedAt ??= finishedAt;
                break;

            case OrderDisplayState.Failed:
                var failed = steps.LastOrDefault(s => s.Status == OrderStepStatus.Active)
                             ?? steps.LastOrDefault(s => s.Status == OrderStepStatus.Done && s.Key != DoneKey);
                if (failed is not null)
                {
                    failed.Status = OrderStepStatus.Failed;
                    failed.EndedAt ??= finishedAt;
                }
                else
                {
                    steps[^1].Status = OrderStepStatus.Failed;
                }

                foreach (var step in steps.Where(s => s.Status == OrderStepStatus.Pending))
                    step.Status = OrderStepStatus.Skipped;
                break;

            case OrderDisplayState.Stopped:
                foreach (var step in steps.Where(s => s.Status is OrderStepStatus.Active or OrderStepStatus.Pending))
                {
                    step.Status = OrderStepStatus.Skipped;
                    if (step.StartedAt is not null)
                        step.EndedAt ??= finishedAt;
                }

                break;

            case OrderDisplayState.Queued or OrderDisplayState.Preparing or OrderDisplayState.NeedsInput:
                foreach (var step in steps)
                    step.Status = OrderStepStatus.Pending;
                break;
        }
    }

    private static string CurrentLabel(IReadOnlyList<OrderStep> steps, OrderDisplay display) => display.State switch
    {
        OrderDisplayState.Preparing => "Getting ready",
        OrderDisplayState.NeedsInput => "Needs your answers",
        OrderDisplayState.Queued => "Waiting to start",
        OrderDisplayState.Delivered or OrderDisplayState.DeliveredWithOpenPoints => "Done",
        OrderDisplayState.Failed => "Something went wrong",
        OrderDisplayState.Stopped => "Stopped",
        _ => steps.LastOrDefault(s => s.Status == OrderStepStatus.Active)?.Label
             ?? steps.FirstOrDefault(s => s.Status == OrderStepStatus.Pending)?.Label
             ?? "Working",
    };

    private sealed class StepDraft(string key, string label)
    {
        public string Key { get; } = key;
        public string Label { get; } = label;
        public OrderStepStatus Status { get; set; } = OrderStepStatus.Pending;
        public DateTimeOffset? StartedAt { get; set; }
        public DateTimeOffset? EndedAt { get; set; }
        public string? Note { get; set; }

        public void Start(DateTimeOffset at)
        {
            StartedAt ??= at;
            EndedAt = null;
            Status = OrderStepStatus.Active;
        }

        public void End(DateTimeOffset? at)
        {
            StartedAt ??= at;
            EndedAt = at;
            Status = OrderStepStatus.Done;
        }
    }
}
