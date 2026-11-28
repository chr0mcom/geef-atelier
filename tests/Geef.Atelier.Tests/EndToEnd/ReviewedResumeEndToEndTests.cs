using Geef.Atelier.Application.Orders;
using Geef.Atelier.Application.Runs;
using Geef.Atelier.Core.Domain;
using Geef.Atelier.Core.Domain.Orders;
using Geef.Atelier.Core.Domain.Review;
using Geef.Atelier.Core.Domain.Review.Style;
using Geef.Atelier.Core.Domain.Warnings;
using Geef.Atelier.Infrastructure.Llm;
using Geef.Atelier.Tests.EndToEnd.Fakes;
using Geef.Atelier.Tests.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static Geef.Atelier.Tests.EndToEnd.ReviewedEndToEnd;

namespace Geef.Atelier.Tests.EndToEnd;

/// <summary>
/// "Resume" on the path with review rounds over the real wiring: a run that only misses its final style edit catches up exactly that,
/// also when it completed or changed an earlier version; every other resumed run goes through the rounds again, taking over its text
/// without a writer call.
/// </summary>
[Collection(EndToEndCollection.Name)]
[Trait("Category", "EndToEnd")]
public sealed class ReviewedResumeEndToEndTests(PostgresFixture postgres)
{
    private const string User = "e2e-reviewed-resume";

    private static Task<AtelierEndToEndHost> StartAsync(PostgresFixture postgres) => ReviewedEndToEnd.StartAsync(postgres, User);

    private static async Task<RunEntity> ResumeAsync(AtelierEndToEndHost host, Guid runId, bool seed = true)
    {
        var resumed = await host.WithScopeAsync(sp => sp.GetRequiredService<IRunService>()
            .ResumeRunAsync(new ResumeOptions(runId, seed, null), User));
        host.ReleaseOrchestrator();
        return await host.WaitForTerminalAsync(resumed);
    }

    [Fact]
    public async Task A_completed_run_without_its_style_edit_catches_up_only_the_style_edit()
    {
        await using var host = await StartAsync(postgres);
        host.Script.Enqueue(ScriptedRole.StyleEditor, ScriptedAnswer.PaymentRequired());
        var (orderId, first) = await host.OrderAsync(User);
        Assert.Equal((RunStatus.Completed, StylePassState.NotApplied), (first.Status, first.Report().Review!.Style.State));
        var before = host.Llm.Calls.Count;

        var second = await ResumeAsync(host, first.Id);

        Assert.Equal([LlmRole.StyleEditor, LlmRole.Fidelity], host.Roles(before));
        Assert.Equal((first.FinalText, (Guid?)first.Id, (int?)2), (second.SeedDraftText, second.ParentRunId, second.OrderVersion));
        Assert.Null(second.RevisionHint);
        Assert.Equal((RunStatus.Completed, (RunOutcome?)RunOutcome.Converged), (second.Status, second.Outcome));
        Assert.Equal(ScriptedReviewDefaults.Shorten(first.FinalText!), second.FinalText);
        Assert.Equal([("Draft", "first"), ("StylePass", "style_applied")],
            (await host.IterationsAsync(second.Id)).Select(i => (i.Kind!, i.Decision!)));
        var report = second.Report();
        var review = report.Review!;
        Assert.Equal((StylePassState.Applied, (int?)1, 2, 2), (review.Style.State, review.CheckedInVersion, review.VersionsWritten, review.DeliveredVersion));
        Assert.Equal(first.Report().Review!.Rounds.Count, review.Rounds.Count);
        Assert.Equal(first.Report().FactCheck!.State, report.FactCheck!.State);
        Assert.Equal(0, report.FactCheck.Calls);
        Assert.DoesNotContain(await host.WarningCodesAsync(second.Id), w => w.StartsWith("style.", StringComparison.Ordinal));
        var result = await host.ResultAsync(orderId, User);
        Assert.Equal((2, second.FinalText), (result.Version, result.Text));
        Assert.Contains(string.Format(OrderCheckLines.CheckedInVersionFormat, 1), result.Checks!.Checked);
        Assert.Contains("The text was checked by 4 independent checks; it was revised once and checked again.", result.Checks.Checked);
    }

    [Fact]
    public async Task A_catch_up_that_fails_again_can_be_resumed_again()
    {
        await using var host = await StartAsync(postgres);
        host.Script.Enqueue(ScriptedRole.StyleEditor, ScriptedAnswer.PaymentRequired(), ScriptedAnswer.PaymentRequired());
        var (_, first) = await host.OrderAsync(User);

        var second = await ResumeAsync(host, first.Id);
        Assert.Equal(StylePassState.NotApplied, second.Report().Review!.Style.State);
        Assert.Contains(RunWarningCodes.StyleNoCredit, await host.WarningCodesAsync(second.Id));
        var third = await ResumeAsync(host, second.Id);

        Assert.Equal((StylePassState.Applied, (int?)1), (third.Report().Review!.Style.State, third.Report().Review!.CheckedInVersion));
        Assert.Equal(2, host.WriterCalls().Count);
    }

    [Fact]
    public async Task A_changed_version_without_its_style_edit_catches_it_up_with_the_conditions_of_the_change()
    {
        await using var host = await StartAsync(postgres);
        var (orderId, first) = await host.OrderAsync(User);
        host.Script.Enqueue(ScriptedRole.Writer, ScriptedAnswer.Content(first.FinalText + "\n\nThe museum is closed on Mondays."));
        host.Script.Enqueue(ScriptedRole.StyleEditor, ScriptedAnswer.Error(502), ScriptedAnswer.Error(502));
        await host.WithScopeAsync(sp => sp.GetRequiredService<IOrderService>()
            .ReviseAsync(new ReviseOrderRequest(orderId, User, "Say that the museum is closed on Mondays.", [], OrderEntry.Web)));
        host.ReleaseOrchestrator();
        await host.WaitForOrderFinishedAsync(orderId);
        var changed = await host.LatestRunAsync(orderId);
        Assert.Equal(StylePassState.NotApplied, changed.Report().Review!.Style.State);
        var before = host.Llm.Calls.Count;

        var caughtUp = await ResumeAsync(host, changed.Id);

        Assert.Equal([LlmRole.StyleEditor, LlmRole.Fidelity], host.Roles(before));
        var kimi = host.Llm.Calls.Skip(before).First();
        Assert.Contains("- Der Text wurde bereits lektoriert. Neu sind nur diese Passagen", kimi.UserPrompt);
        Assert.Contains("„The museum is closed on Mondays.“", kimi.UserPrompt);
        Assert.Equal((3, (RunOutcome?)RunOutcome.Converged), (caughtUp.OrderVersion!.Value, caughtUp.Outcome));
        var report = caughtUp.Report();
        Assert.True(report.Revision);
        Assert.Equal((int?)2, report.Review!.CheckedInVersion);
        Assert.True(report.Review.Style.RewordedOutsideChange > 0);
        Assert.Equal(caughtUp.FinalText, (await host.ResultAsync(orderId, User)).Text);
    }

    [Fact]
    public async Task A_run_with_open_points_whose_style_edit_failed_goes_through_the_rounds_again()
    {
        await using var host = await StartAsync(postgres);
        host.Script.SetResponder(ScriptedRole.RequirementsReview, call => call.EarlierIds() is { Count: > 0 } earlier
            ? Requirements([Met("C1"), Violated("C2", "the closing point")], [.. earlier.Select(id => StillThere(id, "the closing point"))])
            : null);
        host.Script.Enqueue(ScriptedRole.StyleEditor, ScriptedAnswer.PaymentRequired());
        var (_, first) = await host.OrderAsync(User);
        Assert.Equal((RunStatus.Failed, (RunOutcome?)RunOutcome.DeliveredWithOpenPoints, StylePassState.NotApplied),
            (first.Status, first.Outcome, first.Report().Review!.Style.State));
        var before = host.Llm.Calls.Count;

        var second = await ResumeAsync(host, first.Id);

        var roles = host.Roles(before);
        Assert.Contains(LlmRole.RequirementsReview, roles);
        Assert.Contains(LlmRole.ReaderReview, roles);
        Assert.Null(second.Report().Review!.CheckedInVersion);
    }

    [Fact]
    public async Task A_run_that_was_not_fully_checked_asks_the_missing_check_again_on_resume()
    {
        await using var host = await StartAsync(postgres);
        host.Script.SetResponder(ScriptedRole.RequirementsReview, _ => ScriptedAnswer.Error(500));
        host.Script.Enqueue(ScriptedRole.StyleEditor, ScriptedAnswer.PaymentRequired());
        var (_, first) = await host.OrderAsync(User);
        Assert.False(first.Report().Review!.FullyChecked);
        host.Script.SetResponder(ScriptedRole.RequirementsReview, _ => Requirements([Met("C1"), Met("C2")]));
        var before = host.Llm.Calls.Count;

        var second = await ResumeAsync(host, first.Id);

        Assert.Contains(LlmRole.RequirementsReview, host.Roles(before));
        Assert.True(second.Report().Review!.FullyChecked);
    }

    [Fact]
    public async Task A_resumed_text_that_was_delivered_edited_is_edited_again_with_the_note_about_it()
    {
        await using var host = await StartAsync(postgres);
        host.Script.SetResponder(ScriptedRole.RequirementsReview, call => call.EarlierIds() is { Count: > 0 } earlier
            ? Requirements([Met("C1"), Violated("C2", "the closing point")], [.. earlier.Select(id => StillThere(id, "the closing point"))])
            : null);
        var (_, first) = await host.OrderAsync(User);
        Assert.Equal(StylePassState.Applied, first.Report().Review!.Style.State);
        var before = host.Llm.Calls.Count;

        await ResumeAsync(host, first.Id);

        var kimi = host.Llm.Calls.Skip(before).First(c => c.Role == LlmRole.StyleEditor);
        Assert.Contains("- Der Text wurde bereits lektoriert.", kimi.UserPrompt);
    }

    [Fact]
    public async Task A_completed_run_with_its_style_edit_is_not_resumable()
    {
        await using var host = await StartAsync(postgres);
        var (_, run) = await host.OrderAsync(User);

        await Assert.ThrowsAsync<InvalidOperationException>(() => ResumeAsync(host, run.Id));
        await Assert.ThrowsAsync<InvalidOperationException>(() => ResumeAsync(host, run.Id, seed: false));
    }

    [Fact]
    public async Task A_catch_up_is_refused_once_a_later_version_has_a_text()
    {
        await using var host = await StartAsync(postgres);
        host.Script.Enqueue(ScriptedRole.StyleEditor, ScriptedAnswer.PaymentRequired());
        var (orderId, first) = await host.OrderAsync(User);
        host.Script.Enqueue(ScriptedRole.Writer, ScriptedAnswer.Content(first.FinalText + "\n\nThe museum is closed on Mondays."));
        await host.WithScopeAsync(sp => sp.GetRequiredService<IOrderService>()
            .ReviseAsync(new ReviseOrderRequest(orderId, User, "Say that the museum is closed on Mondays.", [], OrderEntry.Web)));
        host.ReleaseOrchestrator();
        await host.WaitForOrderFinishedAsync(orderId);

        var refusal = await Assert.ThrowsAsync<RunNotResumableException>(() => ResumeAsync(host, first.Id));

        Assert.Equal(RevisionLines.StyleCatchUpLaterVersion, refusal.Message);
        Assert.Equal(2, await host.QueryAsync(db => db.Runs.CountAsync(r => r.OrderId == orderId)));
    }

    [Fact]
    public async Task A_resumed_run_with_open_points_takes_over_its_text_without_a_writer_call_and_goes_through_every_round()
    {
        await using var host = await StartAsync(postgres);
        host.Script.SetResponder(ScriptedRole.RequirementsReview, call => call.EarlierIds() is { Count: > 0 } earlier
            ? Requirements([Met("C1"), Violated("C2", "the closing point")], [.. earlier.Select(id => StillThere(id, "the closing point"))])
            : null);
        var (_, first) = await host.OrderAsync(User);
        Assert.Equal((RunStatus.Failed, (RunOutcome?)RunOutcome.DeliveredWithOpenPoints, StylePassState.Applied),
            (first.Status, first.Outcome, first.Report().Review!.Style.State));
        host.Script.SetResponder(ScriptedRole.RequirementsReview, _ => Requirements([Met("C1"), Met("C2")]));
        var before = host.Llm.Calls.Count;

        var second = await ResumeAsync(host, first.Id);

        var roles = host.Roles(before);
        Assert.Equal(0, roles.Count(LlmRole.Executor));
        Assert.Equal((1, 1, 1, 1), (roles.Count(LlmRole.StrategyAdvisor), roles.Count(LlmRole.RequirementsReview),
            roles.Count(LlmRole.ReaderReview), roles.Count(LlmRole.StyleEditor)));
        Assert.Equal(1, host.Llm.Calls.Skip(before).Count(ScriptedLlmEndpoint.IsFactCheckCall));
        var iterations = await host.IterationsAsync(second.Id);
        Assert.Equal(first.FinalText, iterations[0].ArtifactText);
        Assert.Equal((RunOutcome?)RunOutcome.Converged, second.Outcome);
        Assert.Null(second.Report().Review!.CheckedInVersion);
    }

    [Fact]
    public async Task A_resumed_failed_first_draft_goes_through_the_whole_path()
    {
        await using var host = await StartAsync(postgres);
        host.Script.Enqueue(ScriptedRole.Writer, ScriptedAnswer.Error(503, LlmApiError.BackendUnavailableCode));
        var (_, failed) = await host.OrderAsync(User);
        Assert.Equal(RunStatus.Failed, failed.Status);
        var before = host.Llm.Calls.Count;

        var resumed = await ResumeAsync(host, failed.Id, seed: false);

        Assert.Equal(12, host.Roles(before).Count);
        Assert.Equal((RunOutcome?)RunOutcome.Converged, resumed.Outcome);
        Assert.Equal(ReviewStopReason.Clean, resumed.Report().Review!.Stop);
    }
}
