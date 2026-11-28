using Geef.Atelier.Core.Configuration;
using Geef.Atelier.Core.Domain.Review;
using Geef.Atelier.Core.Domain.Review.Style;
using static Geef.Atelier.Tests.Review.Rules.ReviewRuleTestData;

namespace Geef.Atelier.Tests.Review.Rules;

public sealed class RoundPlannerTests
{
    private static readonly RoundState Start = new(1, 1, RoundDecision.First, 0, false, false, false, false, 5, 20_000,
        TimeSpan.FromMinutes(5), null, true, 3_000);

    private static RoundPlan Decide(RoundState state, ReviewOptions? review = null) =>
        RoundPlanner.Decide(state, review ?? ReviewDefaults, StyleDefaults, DirectDefaults);

    [Fact]
    public void A_clean_first_version_goes_to_the_style_edit() =>
        Assert.Equal(new RoundPlan(NextStep.StylePass, ReviewStopReason.Clean), Decide(Start));

    [Fact]
    public void Without_the_style_edit_the_run_is_done() =>
        Assert.Equal(new RoundPlan(NextStep.Finish, ReviewStopReason.Clean), Decide(Start with { StylePassEnabled = false }));

    [Fact]
    public void The_emergency_brake_comes_first()
    {
        var state = Start with { Iterations = 7, OpenBlocking = true, Last = RoundDecision.Repair };

        Assert.Equal(NextStep.Finish, Decide(state).Next);
        Assert.Equal(NextStep.Finish, Decide(state with { Style = new StyleRoundState(1, true, false, false, 0, 0, 0, false, true) }).Next);
    }

    [Theory]
    [InlineData(20, 10_000L, 5)]
    [InlineData(5, 1_999_000L, 5)]
    [InlineData(5, 10_000L, 27)]
    public void No_budget_for_another_revision_ends_the_loop_before_anything_else(int calls, long chars, int minutes)
    {
        var state = Start with
        {
            ModelCalls = calls, InputChars = chars, Elapsed = TimeSpan.FromMinutes(minutes),
            OpenBlocking = true, Last = RoundDecision.Repair,
        };

        Assert.Equal(new RoundPlan(NextStep.StylePass, ReviewStopReason.Budget), Decide(state));
    }

    [Fact]
    public void Without_anything_open_the_stop_is_not_blamed_on_the_budget()
    {
        var late = Start with { Elapsed = TimeSpan.FromMinutes(50), VersionsWritten = 2, Last = RoundDecision.Accepted };

        Assert.Equal(new RoundPlan(NextStep.StylePass, ReviewStopReason.Clean), Decide(late));
        Assert.Equal(ReviewStopReason.Budget, Decide(late with { OpenBlocking = true }).Stop);
    }

    [Fact]
    public void The_calls_of_the_style_edit_stay_reserved()
    {
        Assert.Equal(NextStep.Revise, Decide(Start with { ModelCalls = 19, OpenBlocking = true }).Next);
        Assert.Equal(ReviewStopReason.Budget, Decide(Start with { ModelCalls = 20, OpenBlocking = true }).Stop);
    }

    [Fact]
    public void A_repair_follows_when_a_version_is_left()
    {
        Assert.Equal(NextStep.Repair, Decide(Start with { VersionsWritten = 3, Last = RoundDecision.Repair, RejectionsInARow = 2 }).Next);
        Assert.Equal(ReviewStopReason.MaxVersions, Decide(Start with { VersionsWritten = 4, Last = RoundDecision.Repair }).Stop);
    }

    [Fact]
    public void Four_versions_are_the_most() =>
        Assert.Equal(ReviewStopReason.MaxVersions, Decide(Start with { VersionsWritten = 4, OpenBlocking = true, RevisionFailed = true }).Stop);

    [Fact]
    public void A_failed_or_unconfirmed_revision_ends_the_loop()
    {
        var state = Start with { VersionsWritten = 2, OpenBlocking = true, RejectionsInARow = 2 };

        Assert.Equal(ReviewStopReason.RevisionFailed, Decide(state with { RevisionFailed = true }).Stop);
        Assert.Equal(ReviewStopReason.ReviewersUnavailable, Decide(state with { Last = RoundDecision.Unconfirmed }).Stop);
    }

    [Fact]
    public void Two_rejections_in_a_row_end_the_loop()
    {
        var state = Start with { VersionsWritten = 3, OpenBlocking = true, Last = RoundDecision.Rejected, RejectionsInARow = 2 };

        Assert.Equal(ReviewStopReason.NoProgress, Decide(state).Stop);
        Assert.Equal(NextStep.Revise, Decide(state with { RejectionsInARow = 1 }).Next);
    }

    [Fact]
    public void Blocking_findings_and_untried_check_points_ask_for_a_revision_in_any_round()
    {
        var later = Start with { VersionsWritten = 3, Last = RoundDecision.Accepted };

        Assert.Equal(NextStep.Revise, Decide(later with { OpenBlocking = true }).Next);
        Assert.Equal(NextStep.Revise, Decide(later with { UntriedCheckPoints = true }).Next);
    }

    [Fact]
    public void Hints_are_worth_exactly_one_revision()
    {
        Assert.Equal(NextStep.Revise, Decide(Start with { HintsWorthARound = true }).Next);
        Assert.Equal(ReviewStopReason.Clean,
            Decide(Start with { VersionsWritten = 2, Last = RoundDecision.Accepted, HintsWorthARound = true }).Stop);
    }

    [Fact]
    public void After_a_style_round_the_outcome_rule_decides()
    {
        var retry = new StyleRoundState(1, true, false, false, 0, 0, 0, false, true);
        var done = new StyleRoundState(1, false, false, false, 3, 0, 0, false, true);

        Assert.Equal(new RoundPlan(NextStep.StyleRetry, null), Decide(Start with { Style = retry }));
        Assert.Equal(new RoundPlan(NextStep.Finish, null), Decide(Start with { Style = done }));
    }
}
