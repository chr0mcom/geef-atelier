using Geef.Atelier.Application.Orders;
using Geef.Atelier.Core.Domain.Orders;
using Geef.Atelier.Core.Domain.Review;
using Geef.Atelier.Core.Persistence.Orders;

namespace Geef.Atelier.Tests.Orders;

/// <summary>
/// The progress of a text with review rounds: the planning, every revision with its recheck and the final style edit are shown as
/// they happen, a revision only once it starts, and no step is called done or not needed when it was left out or not used.
/// </summary>
public sealed class OrderProgressMapperReviewTests
{
    private static readonly DateTimeOffset T0 = new(2026, 11, 28, 10, 0, 0, TimeSpan.Zero);

    private static readonly OrderDisplay Working = new(OrderDisplayState.Working, false, false);

    private static readonly OrderDisplay Delivered = new(OrderDisplayState.Delivered, true, true);

    private static readonly OrderReviewProgress Reviewed = new(true);

    private static List<RunEventRow> Events(params (string Type, int? Iteration)[] events) =>
        [.. events.Select((e, i) => new RunEventRow(e.Type, e.Iteration, T0.AddSeconds(i + 1)))];

    /// <summary>The order of events of a default run, as the SDK and the review rounds publish them.</summary>
    private static List<RunEventRow> DefaultRun() => Events(
        ("PipelineStartedEvent", null), ("GroundingStartedEvent", null), ("GroundingCompletedEvent", null),
        ("AdvisorConsultationStartedEvent", 1), ("AdvisorConsultationStartedEvent", 1),
        ("ExecutionStartedEvent", 1), ("ExecutionCompletedEvent", 1), ("RoundDecidedEvent", 1), ("EvaluationRejectedEvent", 1),
        ("AdvisorConsultationStartedEvent", 2), ("RevisionRoundStartedEvent", 2),
        ("ExecutionStartedEvent", 2), ("ExecutionCompletedEvent", 2), ("RoundDecidedEvent", 2), ("EvaluationRejectedEvent", 2),
        ("AdvisorConsultationStartedEvent", 3),
        ("ExecutionStartedEvent", 3), ("StyleRoundStartedEvent", 3), ("ExecutionCompletedEvent", 3), ("RoundDecidedEvent", 3),
        ("EvaluationApprovedEvent", 3), ("PipelineCompletedEvent", null));

    private static OrderProgress Map(OrderDisplay display, List<RunEventRow> events, OrderReviewProgress? review = null) =>
        OrderProgressMapper.Map(display, false, events, T0, display.IsFinished ? T0.AddMinutes(9) : null, T0.AddMinutes(9), review: review ?? Reviewed);

    private static string[] Keys(OrderProgress progress) => [.. progress.Steps.Select(s => s.Key)];

    [Fact]
    public void A_waiting_text_shows_the_planning_and_the_final_style_edit_but_no_revision_yet()
    {
        var progress = Map(new OrderDisplay(OrderDisplayState.Queued, false, false), []);

        Assert.Equal(["plan", "write", "check", "polish", "verify", "done"], Keys(progress));
        Assert.All(progress.Steps, s => Assert.Equal(OrderStepStatus.Pending, s.Status));
        Assert.True(progress.Reviewed);
    }

    [Fact]
    public void With_the_final_style_edit_switched_off_it_is_not_promised()
    {
        var progress = Map(Working, [], new OrderReviewProgress(true, StyleExpected: false));

        Assert.Equal(["plan", "write", "check", "done"], Keys(progress));
    }

    [Theory]
    [InlineData(4, "Planning the text")]
    [InlineData(6, "Writing")]
    [InlineData(7, "Checking")]
    [InlineData(11, "Improving the text")]
    [InlineData(13, "Checking again")]
    [InlineData(18, "Final style edit")]
    [InlineData(19, "Final check")]
    public void The_current_step_follows_the_events(int upTo, string label)
    {
        var progress = Map(Working, [.. DefaultRun().Take(upTo)]);

        Assert.Equal(label, progress.CurrentLabel);
        Assert.Single(progress.Steps, s => s.Status == OrderStepStatus.Active);
    }

    [Fact]
    public void A_finished_default_run_lists_every_step_it_went_through()
    {
        var progress = Map(Delivered, DefaultRun(), Reviewed with { StyleState = StylePassState.Applied });

        Assert.Equal(["plan", "write", "check", "improve", "recheck", "polish", "verify", "done"], Keys(progress));
        Assert.Equal(["Planning the text", "Writing", "Checking", "Improving the text", "Checking again", "Final style edit", "Final check", "Done"],
            progress.Steps.Select(s => s.Label));
        Assert.All(progress.Steps, s => Assert.Equal(OrderStepStatus.Done, s.Status));
        Assert.All(progress.Steps, s => Assert.Null(s.Note));
    }

    [Theory]
    [InlineData(StylePassState.NotApplied, "not used")]
    [InlineData(StylePassState.PartlyApplied, "used in part")]
    [InlineData(StylePassState.AppliedNoChange, "no change")]
    public void What_became_of_the_final_style_edit_is_said_with_its_step(StylePassState state, string note)
    {
        var progress = Map(Delivered, DefaultRun(), Reviewed with { StyleState = state });

        Assert.Equal(note, progress.Steps.Single(s => s.Key == "polish").Note);
    }

    [Fact]
    public void A_final_style_edit_that_never_ran_is_not_done_and_never_not_needed()
    {
        var progress = Map(Delivered, [.. DefaultRun().Take(15)], Reviewed with { StyleState = StylePassState.NotApplied });

        var polish = progress.Steps.Single(s => s.Key == "polish");
        Assert.Equal((OrderStepStatus.Skipped, "not done"), (polish.Status, polish.Note));
        Assert.DoesNotContain(progress.Steps, s => s.Key == "verify");
    }

    [Fact]
    public void A_planning_step_that_failed_is_not_shown_as_completed()
    {
        var progress = Map(Delivered, DefaultRun(), Reviewed with { PlanFailed = true });

        Assert.Equal("could not be completed", progress.Steps.Single(s => s.Key == "plan").Note);
    }

    [Fact]
    public void A_repair_without_a_planning_event_and_a_second_try_of_the_style_edit_each_get_their_own_steps()
    {
        var events = Events(
            ("ExecutionStartedEvent", 1), ("ExecutionCompletedEvent", 1), ("EvaluationRejectedEvent", 1),
            ("RevisionRoundStartedEvent", 2), ("ExecutionStartedEvent", 2), ("ExecutionCompletedEvent", 2), ("EvaluationRejectedEvent", 2),
            ("ExecutionStartedEvent", 3), ("ExecutionCompletedEvent", 3), ("EvaluationRejectedEvent", 3),
            ("ExecutionStartedEvent", 4), ("StyleRoundStartedEvent", 4), ("ExecutionCompletedEvent", 4), ("EvaluationRejectedEvent", 4),
            ("ExecutionStartedEvent", 5), ("StyleRoundStartedEvent", 5), ("ExecutionCompletedEvent", 5), ("EvaluationApprovedEvent", 5));

        var progress = Map(Delivered, events, Reviewed with { StyleState = StylePassState.Applied });

        Assert.Equal(["plan", "write", "check", "improve", "recheck", "improve", "recheck", "polish", "verify", "polish", "verify", "done"], Keys(progress));
        Assert.Equal("Improving the text (time 2)", progress.Steps[5].Label);
        Assert.Equal("Final style edit, second try", progress.Steps[9].Label);
        Assert.Equal(("not used", (string?)null), (progress.Steps[7].Note, progress.Steps[9].Note));
    }

    [Fact]
    public void A_revision_that_turns_into_the_style_edit_is_not_shown_as_an_improvement()
    {
        var events = Events(
            ("ExecutionStartedEvent", 1), ("ExecutionCompletedEvent", 1), ("EvaluationRejectedEvent", 1),
            ("RevisionRoundStartedEvent", 2), ("ExecutionStartedEvent", 2), ("StyleRoundStartedEvent", 2), ("ExecutionCompletedEvent", 2),
            ("EvaluationApprovedEvent", 2));

        var progress = Map(Delivered, events, Reviewed with { StyleState = StylePassState.Applied });

        Assert.Equal(["plan", "write", "check", "polish", "verify", "done"], Keys(progress));
    }

    [Fact]
    public void Only_catching_up_the_style_edit_has_no_planning_writing_or_checking_step()
    {
        var events = Events(
            ("PipelineStartedEvent", null), ("AdvisorConsultationStartedEvent", 1), ("ExecutionStartedEvent", 1), ("ExecutionCompletedEvent", 1),
            ("EvaluationRejectedEvent", 1), ("ExecutionStartedEvent", 2), ("StyleRoundStartedEvent", 2));

        var progress = Map(Working, events, new OrderReviewProgress(true, CatchUpOnly: true));

        Assert.Equal(["polish", "verify", "done"], Keys(progress));
        Assert.Equal("Final style edit", progress.CurrentLabel);
        Assert.True(progress.CatchUpOnly);
    }

    [Fact]
    public void A_text_without_review_rounds_keeps_the_earlier_steps()
    {
        var progress = OrderProgressMapper.Map(Working, false, [new("ExecutionStartedEvent", 1, T0)], T0, null, T0, review: new OrderReviewProgress(false));

        Assert.Equal(["write", "check", "done"], Keys(progress));
        Assert.False(progress.Reviewed);
    }
}
