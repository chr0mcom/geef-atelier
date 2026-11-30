using Geef.Atelier.Application.Orders;
using Geef.Atelier.Core.Configuration;
using Geef.Atelier.Core.Domain.Reports;
using Geef.Atelier.Core.Domain.Review;
using Geef.Atelier.Core.Domain.Review.Style;
using static Geef.Atelier.Tests.Orders.ReviewViewData;

namespace Geef.Atelier.Tests.Orders;

/// <summary>
/// What a person is told about the review rounds: the plan, every round with every check by name and state, what was asked of the
/// writer, what stayed open or was not followed, which version was delivered and what became of the final style edit, never more
/// than was checked.
/// </summary>
public sealed class OrderReviewViewTests
{
    [Fact]
    public void A_report_without_review_rounds_has_no_review_view() =>
        Assert.Null(OrderCheckLines.Review(Report() with { Review = null }));

    [Fact]
    public void The_plan_counts_the_points_asked_for_in_so_many_words()
    {
        var view = OrderCheckLines.Review(Report())!;

        Assert.Equal("The plan listed 2 points to check, 1 of them in your own words.", view.Plan!.Summary);
        Assert.Equal([true, false], view.Plan.Points.Select(p => p.InYourWords));
        Assert.Equal(["Met", "Not met"], view.Plan.Points.Select(p => p.VerdictLabel));
        Assert.Equal(["Say the day first."], view.Plan.Advice);
        Assert.Equal(["Nobody knows the time."], view.Plan.Risks);
    }

    [Fact]
    public void A_substitute_plan_and_a_plan_without_points_asked_for_have_their_own_sentences()
    {
        var fallback = Rubric() with { Origin = RubricOrigin.Fallback, Criteria = [] };
        var derivedOnly = Rubric(new ReportCriterion("C1", CriterionKind.Derived, "Says where.", null, false, "met"));
        var nothing = Rubric() with { Criteria = [] };

        Assert.Equal(OrderCheckLines.PlanFallback, OrderCheckLines.PlanSummary(fallback));
        Assert.Equal(OrderCheckLines.PlanNoExplicitOne, OrderCheckLines.PlanSummary(derivedOnly));
        Assert.Equal(OrderCheckLines.PlanNothing, OrderCheckLines.PlanSummary(nothing));
    }

    [Fact]
    public void Every_round_lists_every_check_by_name_with_its_state_and_what_became_of_the_version()
    {
        var rounds = OrderCheckLines.Review(Report())!.Rounds;

        Assert.Equal(["First draft", "Draft 2: revised", "Final style edit"], rounds.Select(r => r.Title));
        Assert.Equal(["Automatic checks", "Fact check", "Your rules and the purpose", "A critical first reader"], rounds[0].Checks.Select(c => c.Name));
        Assert.Equal(["completed", "completed", "completed", "could not be completed"], rounds[0].Checks.Select(c => c.StateLabel));
        Assert.Equal("Found: 1 point had to be fixed and 2 suggestions.", rounds[0].FoundLine);
        Assert.Equal(OrderCheckLines.OutcomeAccepted, rounds[1].OutcomeLine);
        Assert.Equal("Compared with the best draft before it: 1 earlier point fixed or no longer in the text.", rounds[1].RecheckLine);
        Assert.Equal(["Add where the party is."], rounds[1].AskedOfWriter);
        Assert.Equal("The place is missing.", rounds[1].AdvisorNote);
        Assert.Equal([false, true, false], rounds.Select(r => r.IsDeliveredVersion));
        Assert.Equal(["Checks of the final edit", "Comparison with the checked text"], rounds[2].Checks.Select(c => c.Name));
        Assert.Equal(OrderCheckLines.OutcomeStyleApplied, rounds[2].OutcomeLine);
    }

    [Fact]
    public void A_round_with_a_failed_check_never_says_that_all_checks_found_nothing()
    {
        var view = OrderCheckLines.Review(Report(ReviewViewData.Review([Round(1, 1, RoundKind.Draft, "first")], delivered: 1)))!;

        Assert.Equal(OrderCheckLines.FoundNothingCompleted, view.Rounds[0].FoundLine);
    }

    [Fact]
    public void Steps_without_a_new_version_say_whether_the_revision_failed()
    {
        var rounds = new[]
        {
            Round(1, 1, RoundKind.Draft, "first"),
            Round(2, 1, RoundKind.Revision, "unchanged", revisionFailed: true),
            Round(3, 1, RoundKind.Revision, "unchanged"),
        };

        var view = OrderCheckLines.Review(Report(ReviewViewData.Review(rounds, delivered: 1)))!;

        Assert.Equal(["First draft", "No new draft", "No new draft"], view.Rounds.Select(r => r.Title));
        Assert.Equal(OrderCheckLines.OutcomeRevisionFailed, view.Rounds[1].OutcomeLine);
        Assert.Equal(OrderCheckLines.OutcomeNothingWritten, view.Rounds[2].OutcomeLine);
    }

    [Fact]
    public void A_style_edit_that_was_not_used_is_explained_in_words_and_never_with_an_internal_code()
    {
        var rounds = new[]
        {
            Round(1, 1, RoundKind.Draft, "first"),
            Round(2, 1, RoundKind.StylePass, "style_not_used", reasons: ["rejected"]),
            Round(3, 1, RoundKind.StylePass, "style_not_used", reasons: ["rejected"]),
        };

        var view = OrderCheckLines.Review(Report(ReviewViewData.Review(rounds, style: Style(StylePassState.NotApplied, StylePassReasons.Rejected, 2, 120, 120), delivered: 1)))!;

        Assert.Equal(OrderCheckLines.OutcomeStyleRetry, view.Rounds[1].OutcomeLine);
        Assert.Equal("This edit was not used: it did not keep to your rules or changed what the text says.", view.Rounds[2].OutcomeLine);
        Assert.Equal("Final style edit, second try", view.Rounds[2].Title);
        Assert.All(view.Rounds, r => Assert.Empty(r.Reasons));
        Assert.Equal(("not_used", "Not used"), (view.StyleEdit.StateKey, view.StyleEdit.StateLabel));
        Assert.Equal("Words before the final edit: 120. In the text you received: 120.", view.StyleEdit.WordsLine);
        Assert.Empty(view.StyleEdit.Removed);
    }

    [Fact]
    public void A_style_edit_that_never_ran_is_not_done()
    {
        var view = OrderCheckLines.Review(Report(ReviewViewData.Review(style: Style(StylePassState.NotApplied, StylePassReasons.NotConfigured, 0, 80, 80))))!;

        Assert.Equal(("not_done", "Not done"), (view.StyleEdit.StateKey, view.StyleEdit.StateLabel));
        Assert.Equal("Words in the checked text: 80. In the text you received: 80.", view.StyleEdit.WordsLine);
        Assert.Contains("The final style edit was not used: it is not set up on this server.", view.StyleEdit.Lines);
    }

    [Fact]
    public void A_used_style_edit_gives_the_words_what_it_removed_and_for_a_change_the_first_length()
    {
        var view = OrderCheckLines.Review(Report(), firstVersionWords: 140)!;

        Assert.Equal("Words before the final edit: 120. In the text you received: 100.", view.StyleEdit.WordsLine);
        Assert.Equal("The first version you received had 140 words.", view.StyleEdit.FirstVersionLine);
        Assert.Equal("The final style edit removed 1 heading.", view.StyleEdit.HeadingsLine);
        Assert.Equal(["An old closing line."], view.StyleEdit.Removed);
        Assert.Equal(["We bake the bread ourselves."], view.StyleEdit.RemovedFacts);
    }

    [Fact]
    public void Open_points_unresolved_points_and_suggestions_not_followed_are_listed_with_their_check_and_reason()
    {
        var view = OrderCheckLines.Review(Report())!;

        Assert.Equal(("Your rules and the purpose", "The place is missing."), (view.StillOpen[0].SourceName, view.StillOpen[0].Problem));
        Assert.Equal("A critical first reader", view.NotResolved[0].SourceName);
        Assert.Equal(2, view.NotResolvedMore);
        Assert.Equal((OrderCheckLines.WhyNotWorthAChange, "The note is short on purpose."), (view.NotFollowed[0].Why, view.NotFollowed[0].Reason));
    }

    [Fact]
    public void A_version_that_only_caught_up_the_style_edit_shows_the_earlier_checks_without_the_earlier_style_rounds()
    {
        var view = OrderCheckLines.Review(Report(ReviewViewData.Review(checkedIn: 1)))!;

        Assert.Equal("These checks were made for version 1 of your text, which this version starts from.", view.CheckedInLine);
        Assert.DoesNotContain(view.Rounds, r => r.KindKey == "style");
        Assert.Equal("applied", view.StyleEdit.StateKey);
    }

    [Fact]
    public void Someone_else_never_sees_texts_that_may_repeat_the_About_me_details()
    {
        var view = OrderCheckLines.Review(Report(), hideDetails: true)!;

        Assert.Equal(OrderCheckLines.ReviewHiddenNote, view.HiddenNote);
        Assert.False(view.Plan!.HasDetails);
        Assert.Empty(view.StillOpen);
        Assert.Empty(view.NotResolved);
        Assert.Empty(view.NotFollowed);
        Assert.All(view.Rounds, r => Assert.Empty(r.AskedOfWriter));
        Assert.All(view.Rounds, r => Assert.Null(r.AdvisorNote));
        Assert.Equal(4, view.Rounds[0].Checks.Count);
    }

    [Fact]
    public void A_stored_report_without_the_newer_fields_still_reads()
    {
        var json = RunReportJson.Serialize(Report()).Replace(",\"revisionFailed\":false", string.Empty, StringComparison.Ordinal);

        var view = OrderCheckLines.Review(RunReportJson.TryParse(json)!)!;

        Assert.Equal(3, view.Rounds.Count);
    }

    [Fact]
    public void The_time_sentences_come_from_one_place()
    {
        Assert.Equal("Usually 2 to 10 minutes for a short text. A long text with files can take up to about an hour.", OrderTimeLines.Progress(true));
        Assert.Equal(OrderTimeLines.DirectProgress, OrderTimeLines.Progress(false));
        Assert.Equal(OrderTimeLines.DirectExplained, OrderTimeLines.Explained(false));
    }

    private const int LongTextUpToMinutes = 60;
    private const int AssistantKeepsCheckingMinutes = 45;

    [Fact]
    public void The_time_sentences_stay_within_the_shipped_limits()
    {
        var longest = RoundPlanner.LongestRun(new ReviewOptions(), new StylePassOptions(), new DirectOptions());

        Assert.True(longest <= TimeSpan.FromMinutes(LongTextUpToMinutes), longest.ToString());
        Assert.True(TimeSpan.FromMinutes(AssistantKeepsCheckingMinutes) <= longest, longest.ToString());
        Assert.Contains($"{OrderTimeLines.ShortTextFromMinutes} to {OrderTimeLines.ShortTextToMinutes} minutes", OrderTimeLines.AssistantUsual, StringComparison.Ordinal);
        Assert.Contains($"up to {AssistantKeepsCheckingMinutes} minutes", OrderTimeLines.AssistantComeBack, StringComparison.Ordinal);
        Assert.Contains("about an hour", OrderTimeLines.AssistantUsual, StringComparison.Ordinal);
    }
}
