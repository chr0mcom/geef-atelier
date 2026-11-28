using Geef.Atelier.Application.Orders;
using Geef.Atelier.Core.Domain;
using Geef.Atelier.Core.Domain.Orders;
using Geef.Atelier.Core.Domain.Review;
using Geef.Atelier.Infrastructure.Llm;
using Geef.Atelier.Tests.EndToEnd.Fakes;
using Geef.Atelier.Tests.Persistence;
using Microsoft.Extensions.DependencyInjection;
using static Geef.Atelier.Tests.EndToEnd.ReviewedEndToEnd;

namespace Geef.Atelier.Tests.EndToEnd;

/// <summary>
/// "Change something" on the path with review rounds over the real wiring: the same rounds, the change as the first point of the
/// standard, the earlier text for the requirements review, and a style edit over the whole text that knows the earlier version was
/// already edited and says how many passages outside the change it reworded.
/// </summary>
[Collection(EndToEndCollection.Name)]
[Trait("Category", "EndToEnd")]
public sealed class ReviewedReviseEndToEndTests(PostgresFixture postgres)
{
    private const string User = "e2e-reviewed-revise";
    private const string Change = "Say that the museum is closed on Mondays.";
    private const string ChangeSentence = "The museum is closed on Mondays.";
    private const string AlreadyEditedLine = "- Der Text wurde bereits lektoriert. Neu sind nur diese Passagen";

    private static Task<AtelierEndToEndHost> StartAsync(PostgresFixture postgres) => ReviewedEndToEnd.StartAsync(postgres, User);

    private static async Task<RunEntity> ReviseAsync(AtelierEndToEndHost host, Guid orderId, string change = Change)
    {
        await host.WithScopeAsync(sp => sp.GetRequiredService<IOrderService>()
            .ReviseAsync(new ReviseOrderRequest(orderId, User, change, [], OrderEntry.Web)));
        host.ReleaseOrchestrator();
        await host.WaitForOrderFinishedAsync(orderId);
        return await host.LatestRunAsync(orderId);
    }

    [Fact]
    public async Task A_change_runs_through_the_same_rounds_and_the_style_edit_of_the_whole_text()
    {
        await using var host = await StartAsync(postgres);
        var (orderId, first) = await host.OrderAsync(User);
        var before = host.Llm.Calls.Count;
        host.Script.Enqueue(ScriptedRole.Writer, ScriptedAnswer.Content(first.FinalText + "\n\n" + ChangeSentence));

        var second = await ReviseAsync(host, orderId);

        var roles = host.Roles(before);
        Assert.Equal((1, 1, 1, 1, 1, 1), (roles.Count(LlmRole.StrategyAdvisor), roles.Count(LlmRole.Executor),
            roles.Count(LlmRole.RequirementsReview), roles.Count(LlmRole.ReaderReview), roles.Count(LlmRole.StyleEditor),
            roles.Count(LlmRole.Fidelity)));
        Assert.Equal(1, host.Llm.Calls.Skip(before).Count(ScriptedLlmEndpoint.IsFactCheckCall));
        var calls = host.Llm.Calls.Skip(before).ToList();
        var strategy = calls.Single(c => c.Role == LlmRole.StrategyAdvisor);
        Assert.Contains($"<change>{Change}</change>", strategy.UserPrompt);
        var writer = calls.Single(c => c.Role == LlmRole.Executor);
        Assert.Equal(first.FinalText, writer.Document);
        Assert.Contains("It will be checked against these points:", writer.UserPrompt);
        var requirements = calls.Single(c => c.Role == LlmRole.RequirementsReview);
        Assert.Contains("<earlier_text>", requirements.UserPrompt);
        Assert.Contains("<changed_passages>", requirements.UserPrompt);

        var kimi = calls.Single(c => c.ClientName == HttpClientNames.LlmStyle);
        Assert.Contains(AlreadyEditedLine, kimi.UserPrompt);
        Assert.Contains($"„{ChangeSentence}“", kimi.UserPrompt);
        Assert.Contains("The harbour museum welcomes visitors", kimi.UserPrompt);

        Assert.Equal((RunStatus.Completed, (RunOutcome?)RunOutcome.Converged), (second.Status, second.Outcome));
        var review = second.Report().Review!;
        Assert.Equal("Everything the change does not ask for stays as it is.", review.Rubric!.Criteria[1].Requirement);
        Assert.True(review.Style.RewordedOutsideChange > 0, second.ReportJson);
        Assert.Equal(CriterionVerdictValues.MetBeforeEdit, review.Rubric.Criteria[1].Verdict);
        var result = await host.ResultAsync(orderId, User);
        Assert.Equal(2, result.Version);
        Assert.Contains(review.Style.RewordedOutsideChange == 1
            ? OrderCheckLines.StyleRewordedOne
            : string.Format(OrderCheckLines.StyleRewordedFormat, review.Style.RewordedOutsideChange), result.Checks!.Checked);
    }

    [Fact]
    public async Task A_change_of_a_version_whose_style_edit_failed_gets_no_note_about_an_earlier_edit()
    {
        await using var host = await StartAsync(postgres);
        host.Script.Enqueue(ScriptedRole.StyleEditor, ScriptedAnswer.PaymentRequired());
        var (orderId, first) = await host.OrderAsync(User);
        var before = host.Llm.Calls.Count;
        host.Script.Enqueue(ScriptedRole.Writer, ScriptedAnswer.Content(first.FinalText + "\n\n" + ChangeSentence));

        await ReviseAsync(host, orderId);

        var kimi = host.Llm.Calls.Skip(before).Single(c => c.ClientName == HttpClientNames.LlmStyle);
        Assert.DoesNotContain(AlreadyEditedLine, kimi.UserPrompt);
    }
}
