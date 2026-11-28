using Geef.Atelier.Application.Orders;
using Geef.Atelier.Application.Runs;
using Geef.Atelier.Tests.EndToEnd.Fakes;
using Geef.Atelier.Tests.Persistence;
using Microsoft.Extensions.DependencyInjection;
using static Geef.Atelier.Tests.EndToEnd.ReviewedEndToEnd;

namespace Geef.Atelier.Tests.EndToEnd;

/// <summary>
/// What the person sees over the real wiring: the steps from the stored events, the review rounds from the stored report, and the
/// offer to make only the final style edit when it is the one thing missing.
/// </summary>
[Collection(EndToEndCollection.Name)]
[Trait("Category", "EndToEnd")]
public sealed class ReviewedDisplayEndToEndTests(PostgresFixture postgres)
{
    private const string User = "e2e-reviewed-display";

    private static Task<OrderView> ViewAsync(AtelierEndToEndHost host, Guid orderId) =>
        host.WithScopeAsync(async sp => (await sp.GetRequiredService<IOrderService>().GetAsync(orderId, User))!);

    [Fact]
    public async Task A_default_run_shows_its_steps_every_round_by_name_and_the_final_style_edit()
    {
        await using var host = await ReviewedEndToEnd.StartAsync(postgres, User);

        var (orderId, _) = await host.OrderAsync(User);

        var progress = (await ViewAsync(host, orderId)).Progress;
        Assert.True(progress.Reviewed);
        Assert.Equal(["plan", "write", "check", "improve", "recheck", "polish", "verify", "done"], progress.Steps.Select(s => s.Key));
        Assert.All(progress.Steps, s => Assert.Equal((OrderStepStatus.Done, (string?)null), (s.Status, s.Note)));
        var result = await host.ResultAsync(orderId, User);
        var review = result.Review!;
        Assert.Equal(["First version", "Version 2: revised", "Final style edit"], review.Rounds.Select(r => r.Title));
        Assert.Equal(["Automatic checks", "Fact check", "Your rules and the purpose", "A critical first reader"], review.Rounds[0].Checks.Select(c => c.Name));
        Assert.Equal(["Checks of the final edit", "Comparison with the checked text"], review.Rounds[2].Checks.Select(c => c.Name));
        Assert.NotEmpty(review.Rounds[1].AskedOfWriter);
        Assert.Equal("applied", review.StyleEdit.StateKey);
        Assert.False(result.CanCatchUpStyleEdit);
    }

    [Fact]
    public async Task A_missing_style_edit_is_offered_once_and_catching_it_up_shows_only_its_steps()
    {
        await using var host = await ReviewedEndToEnd.StartAsync(postgres, User);
        host.Script.Enqueue(ScriptedRole.StyleEditor, ScriptedAnswer.PaymentRequired());

        var (orderId, first) = await host.OrderAsync(User);

        var before = await host.ResultAsync(orderId, User);
        Assert.True(before.CanCatchUpStyleEdit);
        Assert.Equal("not_used", before.Review!.StyleEdit.StateKey);
        Assert.Equal("not used", (await ViewAsync(host, orderId)).Progress.Steps.Single(s => s.Key == "polish").Note);

        var resumed = await host.WithScopeAsync(sp => sp.GetRequiredService<IRunService>()
            .ResumeRunAsync(new ResumeOptions(first.Id, true, null), User));
        host.ReleaseOrchestrator();
        await host.WaitForTerminalAsync(resumed);

        var progress = (await ViewAsync(host, orderId)).Progress;
        Assert.True(progress.CatchUpOnly);
        Assert.Equal(["polish", "verify", "done"], progress.Steps.Select(s => s.Key));
        var after = await host.ResultAsync(orderId, User);
        Assert.False(after.CanCatchUpStyleEdit);
        Assert.Equal("applied", after.Review!.StyleEdit.StateKey);
        Assert.NotNull(after.Review.CheckedInLine);
    }
}
