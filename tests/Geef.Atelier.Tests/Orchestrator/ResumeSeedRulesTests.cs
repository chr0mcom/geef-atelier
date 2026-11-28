using Geef.Atelier.Application.Runs;
using Geef.Atelier.Core.Domain;
using Geef.Atelier.Core.Domain.Checks;
using Geef.Atelier.Core.Domain.Reports;
using Geef.Atelier.Core.Domain.Review;
using Geef.Atelier.Core.Domain.Review.Style;

namespace Geef.Atelier.Tests.Orchestrator;

/// <summary>Which text a resumed run starts from, and when it only has to catch up the final style edit.</summary>
public sealed class ResumeSeedRulesTests
{
    [Theory]
    [InlineData(new[] { "first", "accepted", "rejected", "style_not_used" }, "text 2")]
    [InlineData(new[] { "first", "rejected" }, "text 1")]
    [InlineData(new[] { "first", "repair", "unconfirmed" }, "text 1")]
    [InlineData(new string?[] { null, null, null }, "text 3")]
    public void WithoutADeliveredTextTheLastAdoptedVersionIsTheSeed(string?[] decisions, string expected)
    {
        Assert.Equal(expected, Details(null, decisions).SeedText());
    }

    [Fact]
    public void TheDeliveredTextComesFirstAndARunWithoutAnyTextHasNoSeed()
    {
        Assert.Equal("delivered", Details("delivered", ["first"]).SeedText());
        Assert.Null(Details(" ", []).SeedText());
    }

    [Theory]
    [InlineData(StylePassState.NotApplied, StylePassReasons.Credit, true)]
    [InlineData(StylePassState.NotApplied, StylePassReasons.NotConfigured, true)]
    [InlineData(StylePassState.NotApplied, StylePassReasons.SwitchedOff, false)]
    [InlineData(StylePassState.Applied, null, false)]
    [InlineData(StylePassState.PartlyApplied, null, false)]
    [InlineData(StylePassState.AppliedNoChange, null, false)]
    public void OnlyAMissingStyleEditIsCaughtUp(StylePassState state, string? reason, bool expected)
    {
        var parent = Parent(Report(state, reason));

        Assert.Equal(expected, Child(parent, parent.FinalText, null).CatchesUpStyleEditOnly(parent));
    }

    [Fact]
    public void AChangeAnotherSeedAnotherParentOrNoReportGoesThroughAllRounds()
    {
        var parent = Parent(Report(StylePassState.NotApplied, StylePassReasons.Service));

        Assert.False(Child(parent, parent.FinalText, "Make it shorter.").CatchesUpStyleEditOnly(parent));
        Assert.False(Child(parent, "another text", null).CatchesUpStyleEditOnly(parent));
        Assert.False(Child(parent, null, null).CatchesUpStyleEditOnly(parent));
        Assert.False(Child(Parent(parent.ReportJson), parent.FinalText, null).CatchesUpStyleEditOnly(parent));
        var withoutReport = Parent(null);
        Assert.False(Child(withoutReport, withoutReport.FinalText, null).CatchesUpStyleEditOnly(withoutReport));
    }

    [Fact]
    public void A_run_with_another_defect_besides_the_missing_style_edit_goes_through_all_rounds()
    {
        var missing = Report(StylePassState.NotApplied, StylePassReasons.Credit);
        var withOpenPoints = Parent(missing, RunStatus.Failed, RunOutcome.DeliveredWithOpenPoints);
        var openInReport = Parent(Report(StylePassState.NotApplied, StylePassReasons.Credit, openPoint: true));
        var notFullyChecked = Parent(Report(StylePassState.NotApplied, StylePassReasons.Credit, fullyChecked: false));
        var aborted = Parent(missing, RunStatus.Aborted);

        foreach (var parent in new[] { withOpenPoints, openInReport, notFullyChecked, aborted })
            Assert.False(Child(parent, parent.FinalText, null).CatchesUpStyleEditOnly(parent));
    }

    private static RunDetails Details(string? finalText, string?[] decisions)
    {
        var runId = Guid.NewGuid();
        var iterations = decisions
            .Select((decision, index) => new IterationWithFindings(
                new IterationEntity
                {
                    Id = Guid.NewGuid(), RunId = runId, IterationNumber = index + 1, ArtifactText = $"text {index + 1}",
                    CreatedAt = DateTimeOffset.UtcNow, Decision = decision,
                },
                []))
            .Reverse()
            .ToList();
        return new RunDetails(
            new RunEntity { Id = runId, CreatedAt = DateTimeOffset.UtcNow, Status = RunStatus.Failed, BriefingText = "b", FinalText = finalText },
            iterations);
    }

    private static string Report(StylePassState state, string? reason, bool fullyChecked = true, bool openPoint = false) =>
        RunReportJson.Serialize(new RunReport(
            RunReport.CurrentSchemaVersion, RunReport.DirectKind, OrderConstraints.None, [], [], [], 1, 1,
            Review: new RunReportReview(null, [], 1, 1, ReviewStopReason.Clean, fullyChecked,
                openPoint ? [new ReportPoint(FindingSource.Requirements, "C1", "Missing.", null, null, FindingImpact.High)] : [], [], [],
                new ReportStyle(state, reason, "model", null, null, 1, 1, 0, 10, 10, 0, 0, null, [], [], [], [], []),
                1, 1, new Dictionary<string, string>())));

    private static RunEntity Parent(string? reportJson, RunStatus status = RunStatus.Completed,
        RunOutcome outcome = RunOutcome.Converged) => new()
    {
        Id = Guid.NewGuid(), CreatedAt = DateTimeOffset.UtcNow, Status = status, Outcome = outcome, BriefingText = "b",
        OrderId = Guid.NewGuid(), FinalText = "the checked text", ReportJson = reportJson,
    };

    private static RunEntity Child(RunEntity parent, string? seed, string? change) => new()
    {
        Id = Guid.NewGuid(), CreatedAt = DateTimeOffset.UtcNow, Status = RunStatus.Pending, BriefingText = "b",
        ParentRunId = parent.Id, SeedDraftText = seed, RevisionHint = change,
    };
}
