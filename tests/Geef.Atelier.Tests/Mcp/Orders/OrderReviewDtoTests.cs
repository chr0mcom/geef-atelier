using System.Text.Json;
using Geef.Atelier.Application.Orders;
using Geef.Atelier.Core.Domain.Orders;
using Geef.Atelier.Core.Domain.Reports;
using Geef.Atelier.Core.Domain.Review;
using Geef.Atelier.Core.Domain.Review.Style;
using Geef.Atelier.Mcp.Models;
using Geef.Atelier.Mcp.Tools;
using Geef.Atelier.Tests.Orders;

namespace Geef.Atelier.Tests.Mcp.Orders;

/// <summary><c>review</c> of <c>get_order_result</c>: the same facts as the web page, in stable wire names.</summary>
public sealed class OrderReviewDtoTests
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    private static OrderResult Result(RunReport report, bool hideDetails = false) =>
        new OrderResult(Guid.NewGuid(), new OrderDisplay(OrderDisplayState.Delivered, true, true), Guid.NewGuid(), 1, "A text.", 2, [], [], [], [], null)
            .WithReport(report, hideReviewDetails: hideDetails);

    [Fact]
    public void A_text_written_without_review_rounds_has_no_review() =>
        Assert.Null(Result(ReviewViewData.Report() with { Review = null }).ToDto().Review);

    [Fact]
    public void The_review_carries_the_numbers_the_states_and_the_lists()
    {
        var review = Result(ReviewViewData.Report()).ToDto().Review!;

        Assert.Equal(2, review.VersionsWritten);
        Assert.Equal(2, review.DeliveredVersion);
        Assert.True(review.FullyChecked);
        Assert.Equal("clean", review.Stop);
        Assert.Equal("applied", review.StyleEdit);
        Assert.Null(review.StyleEditReason);
        Assert.Equal(120, review.WordsBeforeStyleEdit);
        Assert.Equal(100, review.WordsAfterStyleEdit);
        Assert.Equal(12, review.ModelCalls);
        Assert.Equal(0, review.RewordedOutsideChange);
        var open = Assert.Single(review.StillOpen);
        Assert.Equal("The place is missing.", open.Problem);
        Assert.Equal("the place", open.Missing);
        Assert.Equal("See you.", Assert.Single(review.NotResolved).Excerpt);
        Assert.Equal("Not worth a change", Assert.Single(review.NotFollowed).Why);
        Assert.Equal(["An old closing line.", "We bake the bread ourselves."], review.RemovedByStyleEdit);
        Assert.Equal(2, review.NotResolvedMore);
        Assert.Null(review.HiddenNote);
    }

    [Theory]
    [InlineData(StylePassState.NotApplied, StylePassReasons.Credit, "not_applied", OrderCheckLines.StyleReasonCredit)]
    [InlineData(StylePassState.NotApplied, null, "not_applied", OrderCheckLines.StyleReasonUnknown)]
    [InlineData(StylePassState.PartlyApplied, null, "partly_applied", null)]
    [InlineData(StylePassState.AppliedNoChange, null, "applied_no_change", null)]
    public void A_final_style_edit_that_is_not_applied_in_full_is_named_with_its_reason_and_a_note(
        StylePassState state, string? reason, string wire, string? phrase)
    {
        var report = ReviewViewData.Report(ReviewViewData.Review(style: ReviewViewData.Style(state, reason)));

        var dto = Result(report).ToDto();

        Assert.Equal(wire, dto.Review!.StyleEdit);
        Assert.Equal(phrase, dto.Review.StyleEditReason);
        Assert.Contains(OrderDtoMappings.StyleEditNotAppliedNote, dto.Note, StringComparison.Ordinal);
    }

    [Fact]
    public void An_applied_style_edit_adds_no_note_about_it_and_listed_points_are_marked_as_content()
    {
        var note = Result(ReviewViewData.Report()).ToDto().Note!;

        Assert.DoesNotContain(OrderDtoMappings.StyleEditNotAppliedNote, note, StringComparison.Ordinal);
        Assert.Contains(OrderDtoMappings.ReviewPointsNote, note, StringComparison.Ordinal);
    }

    [Fact]
    public void Hidden_details_leave_the_lists_empty_and_say_so()
    {
        var review = Result(ReviewViewData.Report(), hideDetails: true).ToDto().Review!;

        Assert.Empty(review.StillOpen);
        Assert.Empty(review.NotResolved);
        Assert.Empty(review.NotFollowed);
        Assert.Equal(OrderCheckLines.ReviewHiddenNote, review.HiddenNote);
    }

    [Fact]
    public void Every_stop_reason_and_style_state_has_a_stable_wire_name()
    {
        var stops = Enum.GetValues<ReviewStopReason>().Select(s => s.ToWire()).ToList();
        var states = Enum.GetValues<StylePassState>().Select(s => s.ToWire()).ToList();

        Assert.Equal(stops.Count, stops.Distinct().Count());
        Assert.Equal(["applied", "partly_applied", "applied_no_change", "not_applied"], states);
        Assert.All(stops.Concat(states), n => Assert.Matches("^[a-z]+(_[a-z]+)*$", n));
    }

    [Fact]
    public void The_review_is_serialised_in_camel_case_as_the_last_field()
    {
        var json = JsonSerializer.Serialize(Result(ReviewViewData.Report()).ToDto(), Web);

        Assert.Contains("\"review\":{\"versionsWritten\":2,", json, StringComparison.Ordinal);
        Assert.Contains("\"styleEdit\":\"applied\"", json, StringComparison.Ordinal);
        Assert.Contains("\"wordsBeforeStyleEdit\":120,\"wordsAfterStyleEdit\":100,\"modelCalls\":12", json, StringComparison.Ordinal);
        Assert.Equal(nameof(OrderResultDto.Review), typeof(OrderResultDto).GetConstructors().Single().GetParameters()[^1].Name);
    }

    [Fact]
    public void Revising_says_that_the_final_style_step_can_reword_other_passages()
    {
        Assert.Contains("Where a final style edit runs, it can also reword other passages, and the report then names the number",
            ReviseOrderTool.ToolDescription, StringComparison.Ordinal);
        Assert.Contains(GetOrderResultTool.ReviewRule, GetOrderResultTool.ToolDescription, StringComparison.Ordinal);
    }
}
