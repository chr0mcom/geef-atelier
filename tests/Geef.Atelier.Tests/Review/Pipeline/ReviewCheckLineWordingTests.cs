using System.Reflection;
using Geef.Atelier.Application.Orders;
using Geef.Atelier.Core.Domain.Checks;
using Geef.Atelier.Core.Domain.Reports;
using Geef.Atelier.Core.Domain.Review;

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

    private static ReportRound Round(int iteration, RoundKind kind, string decision) =>
        new(iteration, iteration, kind,
            [new ReportReviewer("Automatic checks", "answered", null), new ReportReviewer("A critical first reader", "answered", "m")],
            0, 0, 0, decision, [], [], 0, 0, 0, 0);
}
