using Bunit;
using Bunit.TestDoubles;
using Geef.Atelier.Application.Orders;
using Geef.Atelier.Application.Runs;
using Geef.Atelier.Core.Configuration;
using Geef.Atelier.Core.Domain;
using Geef.Atelier.Core.Domain.Crew;
using Geef.Atelier.Core.Domain.Orders;
using Geef.Atelier.Core.Domain.Reports;
using Geef.Atelier.Core.Domain.Review;
using Geef.Atelier.Core.Domain.Review.Style;
using Geef.Atelier.Tests.Orders;
using Geef.Atelier.Web.Components;
using Geef.Atelier.Web.Components.Pages;
using Geef.Atelier.Web.Components.UI.Orders;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using static Geef.Atelier.Tests.Orders.ReviewViewData;

namespace Geef.Atelier.Tests.Web.Components.Orders;

/// <summary>
/// The person sees under their text the plan (the advice folded), every round with every check by name and state, what was asked of
/// the writer, what stayed open or was not followed, which version they got and the final style edit with its state, once each.
/// </summary>
public sealed class ReviewDisplayTests : TestContext
{
    private static OrderResult Result(RunReport report, bool canCatchUp = false) =>
        OrderTestData.Result(OrderTestData.View(OrderDisplayState.Delivered)) with
        {
            Checks = OrderCheckLines.Build(report, false),
            Review = OrderCheckLines.Review(report),
            CanCatchUpStyleEdit = canCatchUp,
        };

    [Fact]
    public void The_checks_step_by_step_are_folded_while_the_open_points_and_the_style_edit_stay_in_view()
    {
        var cut = RenderComponent<OrderChecksPanel>(p => p.Add(c => c.Result, Result(Report())).Add(c => c.Language, "en"));

        var rounds = cut.Find("[data-testid='order-review-rounds']");
        Assert.Equal("DETAILS", rounds.TagName);
        Assert.False(rounds.HasAttribute("open"));
        Assert.Equal(OrderCheckLines.RoundsHeading, rounds.QuerySelector("summary h3")!.TextContent);
        Assert.Null(cut.Find("[data-testid='order-review-open']").Closest("details"));
        Assert.Null(cut.Find("[data-testid='order-review-style']").Closest("details"));
    }

    [Fact]
    public void Every_round_every_check_and_the_final_style_edit_are_plain_to_see()
    {
        var cut = RenderComponent<OrderChecksPanel>(p => p.Add(c => c.Result, Result(Report())).Add(c => c.Language, "en"));

        Assert.Equal("The plan listed 2 points to check, 1 of them in your own words.", cut.Find("[data-testid='order-review-plan-summary']").TextContent);
        Assert.Equal(3, cut.FindAll("[data-testid='order-review-round']").Count);
        var first = cut.FindAll("[data-testid='order-review-round']")[0];
        Assert.Equal(["Automatic checks", "Fact check", "Your rules and the purpose", "A critical first reader"],
            first.QuerySelectorAll(".review-check-name").Select(e => e.TextContent));
        Assert.Equal("failed", first.QuerySelectorAll("[data-testid='order-review-check']")[3].GetAttribute("data-state"));
        Assert.Contains("could not be completed", first.TextContent, StringComparison.Ordinal);
        Assert.Contains("Add where the party is.", cut.Find("[data-testid='order-review-asked']").TextContent, StringComparison.Ordinal);
        Assert.Equal(OrderCheckLines.DeliveredThenEditedMark, cut.Find("[data-testid='order-review-delivered']").TextContent);
        Assert.NotEmpty(cut.FindAll("[data-testid='order-review-open']"));
        Assert.NotEmpty(cut.FindAll("[data-testid='order-review-not-resolved']"));
        Assert.NotEmpty(cut.FindAll("[data-testid='order-review-not-followed']"));
        Assert.Equal("Used", cut.Find("[data-testid='order-review-style-state']").TextContent);
        Assert.Contains("120", cut.Find("[data-testid='order-review-words']").TextContent, StringComparison.Ordinal);
        Assert.Contains("We bake the bread ourselves.", cut.Find("[data-testid='order-review-removed-facts']").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void The_advice_is_folded_and_each_sentence_about_the_style_edit_appears_once()
    {
        var result = Result(Report());

        var cut = RenderComponent<OrderChecksPanel>(p => p.Add(c => c.Result, result));

        var advice = cut.Find("details[data-testid='order-review-advice']");
        Assert.False(advice.HasAttribute("open"));
        Assert.Equal(OrderCheckLines.PlanDetailsLabel, advice.QuerySelector("summary")!.TextContent);
        Assert.Contains("Say the day first.", advice.TextContent, StringComparison.Ordinal);
        Assert.NotEmpty(cut.FindAll("details[data-testid='order-review-advisor-note']"));
        var text = cut.Find("[data-testid='order-checks']").TextContent;
        foreach (var line in result.Review!.StyleEdit.Lines)
            Assert.Equal(text.IndexOf(line, StringComparison.Ordinal), text.LastIndexOf(line, StringComparison.Ordinal));
        Assert.Equal(OrderCheckLines.Limits, cut.Find("[data-testid='order-checks'] > p:last-child").TextContent);
    }

    [Fact]
    public void The_progress_says_what_will_be_shown_and_how_long_it_usually_takes()
    {
        var reviewed = new OrderProgress([new OrderStep("polish", "Final style edit", OrderStepStatus.Skipped, null, null, "not done")], "Done",
            TimeSpan.Zero, Reviewed: true);

        var cut = RenderComponent<OrderProgressSteps>(p => p.Add(c => c.Progress, reviewed));

        Assert.StartsWith(OrderTimeLines.ReviewedUsual, cut.Find("[data-testid='order-progress-hint']").TextContent, StringComparison.Ordinal);
        Assert.Equal(OrderProgressSteps.ReviewedSentence, cut.Find("[data-testid='order-progress-promise']").TextContent);
        Assert.Equal("not done", cut.Find(".order-step-time").TextContent);

        var catchUp = RenderComponent<OrderProgressSteps>(p => p.Add(c => c.Progress, reviewed with { CatchUpOnly = true }));
        Assert.Equal(OrderProgressSteps.CloseSentence, catchUp.Find("[data-testid='order-progress-hint']").TextContent);

        var direct = RenderComponent<OrderProgressSteps>(p => p.Add(c => c.Progress, reviewed with { Reviewed = false }));
        Assert.StartsWith(OrderTimeLines.DirectProgress, direct.Find("[data-testid='order-progress-hint']").TextContent, StringComparison.Ordinal);
        Assert.Empty(direct.FindAll("[data-testid='order-progress-promise']"));
    }

    [Fact]
    public void The_button_makes_only_the_final_style_edit_from_the_delivered_text()
    {
        var runs = new RecordingRunService(null);
        Register(runs);
        var runId = Guid.NewGuid();
        Guid? started = null;

        var cut = RenderComponent<FinalEditCatchUp>(p => p.Add(c => c.RunId, runId).Add(c => c.RequestingUsername, "ana")
            .Add(c => c.OnStarted, (Guid id) => started = id));
        cut.Find("[data-testid='final-edit-catch-up-button']").Click();

        cut.WaitForAssertion(() => Assert.NotNull(started));
        Assert.Equal((runId, true, (int?)null), (runs.Options!.ParentRunId, runs.Options.UseSeedDraft, runs.Options.MaxIterationsOverride));
        Assert.Equal("ana", runs.Username);
    }

    [Fact]
    public void A_refused_catch_up_says_why()
    {
        Register(new RecordingRunService(new RunNotResumableException(RevisionLines.StyleCatchUpLaterVersion)));

        var cut = RenderComponent<FinalEditCatchUp>(p => p.Add(c => c.RunId, Guid.NewGuid()));
        cut.Find("[data-testid='final-edit-catch-up-button']").Click();

        cut.WaitForAssertion(() => Assert.Equal(RevisionLines.StyleCatchUpLaterVersion, cut.Find("[data-testid='final-edit-catch-up-error']").TextContent));
    }

    [Theory]
    [InlineData(StylePassMode.On, true)]
    [InlineData(StylePassMode.Off, false)]
    public void The_run_page_shows_each_round_with_its_decision_and_unused_versions_and_offers_the_missing_edit(StylePassMode mode, bool offered)
    {
        var rounds = new[]
        {
            Round(1, 1, RoundKind.Draft, "first", blocking: 1),
            Round(2, 2, RoundKind.Revision, "unconfirmed", changes: ["Add the place."]),
            Round(3, 1, RoundKind.StylePass, "style_not_used", reasons: ["service"]),
        };
        var report = Report(ReviewViewData.Review(rounds, style: Style(StylePassState.NotApplied, StylePassReasons.Service, 1, 90, 90), delivered: 1)
            with { Open = [] });
        var runId = Guid.NewGuid();
        Register(new RecordingRunService(null, Details(runId, report)));
        Services.Configure<StylePassOptions>(o => o.Mode = mode);

        var cut = RenderComponent<RunDetail>(p => p.Add(c => c.RunId, runId));

        Assert.StartsWith("With review rounds · 3 steps", cut.Find("[data-testid='run-rounds']").TextContent.Trim(), StringComparison.Ordinal);
        Assert.Equal(["first draft", "revised draft, not re-checked", "style edit, not used"],
            cut.FindAll("[data-testid='iter-kind']").Select(e => e.TextContent));
        Assert.Contains("Add the place.", cut.Markup, StringComparison.Ordinal);
        Assert.DoesNotContain("Resolved in the next round", cut.Markup, StringComparison.Ordinal);
        Assert.DoesNotContain("Carried into round", cut.Markup, StringComparison.Ordinal);
        Assert.Contains("had to be fixed", cut.Find("[data-testid='finding-note']").TextContent, StringComparison.Ordinal);
        Assert.Contains("Advisors", cut.Find("[data-testid='advisor-cost']").TextContent, StringComparison.Ordinal);
        Assert.NotEmpty(cut.FindAll("[data-testid='run-review']"));
        Assert.Equal(offered ? 1 : 0, cut.FindAll("[data-testid='final-edit-catch-up']").Count);
    }

    [Theory]
    [InlineData("user", true, 1)]
    [InlineData("user", false, 0)]
    [InlineData("an-administrator", true, 0)]
    public void The_run_page_offers_the_missing_edit_only_to_the_person_who_ordered_and_only_while_it_can_run(string viewer, bool canRun,
        int buttons)
    {
        var report = Report(ReviewViewData.Review(style: Style(StylePassState.NotApplied, StylePassReasons.Service, 1, 90, 90), delivered: 1)
            with { Open = [] });
        var runId = Guid.NewGuid();
        var runs = new RecordingRunService(null, Details(runId, report));
        Services.AddSingleton<IFinalEditAvailability>(new FixedAvailability(canRun));
        Register(runs, viewer);
        Services.Configure<StylePassOptions>(o => o.Mode = StylePassMode.On);

        var cut = RenderComponent<RunDetail>(p => p.Add(c => c.RunId, runId));

        Assert.NotEmpty(cut.FindAll("[data-testid='run-review']"));
        Assert.Equal(buttons, cut.FindAll("[data-testid='final-edit-catch-up']").Count);
    }

    private sealed class FixedAvailability(bool canRun) : IFinalEditAvailability
    {
        public Task<bool> CanRunAsync(CancellationToken ct = default) => Task.FromResult(canRun);
    }

    private static RunDetails Details(Guid runId, RunReport report)
    {
        IterationWithFindings Iteration(int number, string kind, string decision, params FindingEntity[] findings)
        {
            var id = findings.Length > 0 ? findings[0].IterationId : Guid.NewGuid();
            return new IterationWithFindings(new IterationEntity
            {
                Id = id, RunId = runId, IterationNumber = number, ArtifactText = $"Version text {number}", CreatedAt = DateTimeOffset.UtcNow,
                Kind = kind, Decision = decision, AdvisorsCostEur = number == 2 ? 0.02m : null,
            }, findings);
        }

        var finding = new FindingEntity
        {
            Id = Guid.NewGuid(), IterationId = Guid.NewGuid(), ReviewerName = "requirements-review", Severity = FindingSeverity.Major,
            Message = "The place is missing.", CreatedAt = DateTimeOffset.UtcNow, Category = "requirements-check",
            Disposition = nameof(FindingDisposition.Blocking),
        };
        var snapshot = System.Text.Json.JsonSerializer.Serialize(
            new CrewSnapshot(CrewSnapshot.CurrentSchemaVersion, SystemCrew.ReviewedTemplateName, SystemCrew.DirectWriterProfile,
                [SystemCrew.DeterministicChecksProfile, SystemCrew.RequirementsReviewProfile], EvaluationStrategy.Staged, null),
            new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web));
        return new RunDetails(
            new RunEntity
            {
                Id = runId, CreatedAt = DateTimeOffset.UtcNow, Status = RunStatus.Completed, Outcome = RunOutcome.Converged,
                BriefingText = "A notice", CreatedByUser = "user", FinalText = "Version text 1", OrderId = Guid.NewGuid(), OrderVersion = 1,
                CrewTemplateName = SystemCrew.ReviewedTemplateName, CrewSnapshot = snapshot, ReportJson = RunReportJson.Serialize(report),
            },
            [Iteration(1, "Draft", "first", finding), Iteration(2, "Revision", "unconfirmed"), Iteration(3, "StylePass", "style_not_used")]);
    }

    private void Register(RecordingRunService runs, string viewer = "user")
    {
        Services.AddSingleton<IRunService>(runs);
        Services.AddScoped<CircuitDataGate>();
        Services.AddSingleton<Geef.Atelier.Web.Notifications.IRunUpdateFeed>(sp => new Geef.Atelier.Web.Notifications.InProcessRunUpdateFeed(
            sp.GetRequiredService<IServiceScopeFactory>(), NullLogger<Geef.Atelier.Web.Notifications.InProcessRunUpdateFeed>.Instance));
        Services.AddSingleton(typeof(ILogger<>), typeof(NullLogger<>));
        var authorization = this.AddTestAuthorization().SetAuthorized(viewer);
        if (viewer != "user")
            authorization.SetRoles("admin");
    }

    private sealed class RecordingRunService(Exception? refusal, RunDetails? details = null) : IRunService
    {
        public ResumeOptions? Options { get; private set; }
        public string? Username { get; private set; }

        public Task<Guid> ResumeRunAsync(ResumeOptions options, string? requestingUsername, CancellationToken cancellationToken = default)
        {
            Options = options;
            Username = requestingUsername;
            return refusal is null ? Task.FromResult(Guid.NewGuid()) : Task.FromException<Guid>(refusal);
        }

        public Task<RunViewModel?> GetRunViewAsync(Guid runId, string? requestingUsername, CancellationToken cancellationToken = default) =>
            Task.FromResult(details is null ? null : new RunViewModel(details, CrewSnapshot.Deserialize(details.Run.CrewSnapshot!), []));

        public Task<RunDetails?> GetRunDetailsAsync(Guid runId, string? requestingUsername, CancellationToken cancellationToken = default) =>
            Task.FromResult(details);

        public Task<RunEntity?> GetRunAsync(Guid runId, string? requestingUsername, CancellationToken cancellationToken = default) =>
            Task.FromResult(details?.Run);

        public Task<IReadOnlyList<RunEntity>> ListRunsAsync(int limit = 20, RunStatus? statusFilter = null, string? requestingUsername = null,
            CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<RunEntity>>([]);

        public Task<bool> CancelRunAsync(Guid runId, string? requestingUsername, CancellationToken cancellationToken = default) => Task.FromResult(false);

        public Task<bool> DeleteRunAsync(Guid runId, string? requestingUsername, CancellationToken cancellationToken = default) => Task.FromResult(false);

        public Task<IReadOnlyList<Geef.Atelier.Core.Domain.Warnings.RunWarningEntity>> ListRunWarningsAsync(Guid runId, string? requestingUsername,
            CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<Geef.Atelier.Core.Domain.Warnings.RunWarningEntity>>([]);
    }
}
