using System.Reflection;
using Geef.Atelier.Application.Orders;
using Geef.Atelier.Core.Domain.Checks;
using Geef.Atelier.Core.Domain.Reports;
using Geef.Atelier.Core.Domain.Review;
using Geef.Atelier.Core.Domain.Review.Style;

namespace Geef.Atelier.Tests.Review.Pipeline;

/// <summary>No sentence for the person claims more than was checked.</summary>
public sealed class ReviewCheckLineWordingTests
{
    [Fact]
    public void No_sentence_says_that_no_fact_was_changed_or_that_points_are_met_without_naming_the_checked_text()
    {
        var sentences = typeof(OrderCheckLines).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(f => f.IsLiteral && f.FieldType == typeof(string))
            .Select(f => (string)f.GetRawConstantValue()!)
            .ToList();

        Assert.NotEmpty(sentences);
        Assert.DoesNotContain(sentences, s => s.Contains("no fact was changed", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(sentences, s => s.Contains("points are met", StringComparison.OrdinalIgnoreCase));
        Assert.All(sentences.Where(s => s.Contains("points were met", StringComparison.OrdinalIgnoreCase)),
            s => Assert.Contains("checked text", s, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(new[] { "accepted", "unchanged" }, "; it was revised once and checked again.")]
    [InlineData(new[] { "rejected", "accepted" }, "; it was revised 2 times and checked again each time.")]
    [InlineData(new[] { "unconfirmed" }, "; it was revised once.")]
    [InlineData(new[] { "unchanged" }, "independent checks.")]
    public void Only_revisions_that_changed_the_text_count_and_checked_again_is_said_only_when_it_happened(string[] decisions, string end)
    {
        var rounds = new List<ReportRound> { Round(1, RoundKind.Draft, "first") };
        rounds.AddRange(decisions.Select((d, i) => Round(i + 2, RoundKind.Revision, d)));
        var review = new RunReportReview(null, rounds, rounds.Count, 1, ReviewStopReason.Clean, true, [], [], [],
            new ReportStyle(StylePassState.NotApplied, "service", "m", null, null, 0, 0, 0, 10, 10, 0, 0, null, [], [], [], [], []),
            1, 1, new Dictionary<string, string>());
        var report = new RunReport(3, "direct", OrderConstraints.None, [], [], [], 1, rounds.Count, Review: review);

        var lines = OrderCheckLines.Build(report, hasOpenPoints: false).Checked;

        Assert.EndsWith(end, lines[0], StringComparison.Ordinal);
    }

    private static ReportStyle Style(StylePassState state, string? reason = null, int unverified = 0) =>
        new(state, reason, "m", null, null, 1, 1, 0, 120, 100, 0, 0, null, [], [], [], [], [], unverified);

    private static OrderChecksView View(ReportStyle style, IReadOnlyList<ReportPoint>? notResolved = null,
        IReadOnlyList<ReportNotFollowed>? notFollowed = null, params ReportRound[] rounds)
    {
        var review = new RunReportReview(null, rounds.Length == 0 ? [Round(1, RoundKind.Draft, "first")] : rounds, 1, 1,
            ReviewStopReason.Clean, true, [], notResolved ?? [], notFollowed ?? [], style, 1, 1, new Dictionary<string, string>());
        return OrderCheckLines.Build(new RunReport(3, "direct", OrderConstraints.None, [], [], [], 1, 1, Review: review), false);
    }

    [Theory]
    [InlineData(StylePassState.Applied)]
    [InlineData(StylePassState.PartlyApplied)]
    public void A_comparison_with_unverifiable_differences_is_never_said_to_have_found_no_changed_fact(StylePassState state)
    {
        var view = View(Style(state, unverified: 1));

        Assert.DoesNotContain(view.Checked, line => line.Contains("found no changed fact", StringComparison.Ordinal));
        Assert.Contains(view.Checked, line => line.Contains("not certain that no fact changed", StringComparison.Ordinal));
        Assert.Equal(OrderCheckLines.ToReviewStyleUnverified, view.ToReview);
    }

    [Fact]
    public void A_style_edit_not_used_for_a_rule_does_not_claim_that_it_changed_the_meaning_only()
    {
        var view = View(Style(StylePassState.NotApplied, StylePassReasons.Rejected));

        Assert.Contains("The final style edit was not used: it did not keep to your rules or changed what the text says.", view.Checked);
    }

    [Fact]
    public void Nothing_to_look_at_is_never_said_while_a_point_was_not_resolved_not_followed_or_not_checked_again()
    {
        var point = new ReportPoint(FindingSource.Reader, null, "Unklar.", "x", null, FindingImpact.Medium);

        var notResolved = View(Style(StylePassState.Applied), notResolved: [point]);
        var notFollowed = View(Style(StylePassState.Applied), notFollowed: [new ReportNotFollowed("x", "outranked", "y")]);
        var unconfirmed = View(Style(StylePassState.Applied), null, null,
            Round(1, RoundKind.Draft, "first"), Round(2, RoundKind.Revision, "unconfirmed"));

        Assert.All([notResolved, notFollowed, unconfirmed],
            view => Assert.NotEqual(OrderCheckLines.ToReviewNothing, view.ToReview));
    }

    [Fact]
    public void Only_the_checks_of_the_delivered_version_are_counted()
    {
        var first = Round(1, RoundKind.Draft, "first") with
        {
            Reviewers = [new ReportReviewer("Automatic checks", "answered", null), new ReportReviewer("Requirements", "failed", "m")],
        };
        var rejected = Round(2, RoundKind.Revision, "rejected");

        var view = View(Style(StylePassState.Applied), null, null, first, rejected);

        Assert.StartsWith("The text was checked by 1 independent check;", view.Checked[0], StringComparison.Ordinal);
    }

    private static ReportRound Round(int iteration, RoundKind kind, string decision) =>
        new(iteration, iteration, kind,
            [new ReportReviewer("Automatic checks", "answered", null), new ReportReviewer("A critical first reader", "answered", "m")],
            0, 0, 0, decision, [], [], 0, 0, 0, 0);
}
