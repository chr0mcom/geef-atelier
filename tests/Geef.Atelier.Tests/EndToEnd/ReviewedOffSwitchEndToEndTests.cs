using Geef.Atelier.Core.Configuration;
using Geef.Atelier.Core.Domain;
using Geef.Atelier.Core.Domain.Crew;
using Geef.Atelier.Infrastructure.Llm;
using Geef.Atelier.Tests.EndToEnd.Fakes;
using Geef.Atelier.Tests.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace Geef.Atelier.Tests.EndToEnd;

/// <summary>The off switch over the real wiring: with <c>Review:Mode = Off</c> a run takes the direct path with none of the new roles.</summary>
[Collection(EndToEndCollection.Name)]
[Trait("Category", "EndToEnd")]
public sealed class ReviewedOffSwitchEndToEndTests(PostgresFixture postgres)
{
    private const string User = "e2e-reviewed-off";

    private static readonly LlmRole[] NewRoles =
    [
        LlmRole.StrategyAdvisor, LlmRole.RequirementsReview, LlmRole.ReaderReview, LlmRole.IterationAdvisor, LlmRole.Fidelity,
        LlmRole.StyleEditor,
    ];

    private static async Task AssertDirectAsync(AtelierEndToEndHost host, string user)
    {
        var (_, run) = await host.OrderAsync(user);

        Assert.Equal(SystemCrew.DirectTemplateName, CrewSnapshot.DeserializeForRun(run.CrewSnapshot).TemplateName);
        Assert.Equal((RunStatus.Completed, (RunOutcome?)RunOutcome.Converged), (run.Status, run.Outcome));
        Assert.DoesNotContain(host.Llm.Calls, c => NewRoles.Contains(c.Role));
        Assert.Empty(host.Llm.CallsOn(HttpClientNames.LlmStyle));
        Assert.All(await host.IterationsAsync(run.Id), i => Assert.Null(i.Kind));
        Assert.Null(run.Report().Review);
    }

    [Fact]
    public async Task With_the_switch_off_a_run_takes_the_direct_path()
    {
        await using var host = await AtelierEndToEndHost.StartAsync(postgres, AtelierEndToEndHost.DirectPath());

        await AssertDirectAsync(host, User);
    }

    [Fact]
    public async Task An_override_for_one_person_leaves_everyone_else_on_the_direct_path()
    {
        await using var host = await AtelierEndToEndHost.StartAsync(postgres,
            AtelierEndToEndHost.DirectPath(AtelierEndToEndHost.ReviewedFor("someone-else")));

        await AssertDirectAsync(host, User);
    }

    [Fact]
    public async Task An_override_can_switch_one_person_off_while_the_path_is_on()
    {
        await using var host = await AtelierEndToEndHost.StartAsync(postgres, services => services.PostConfigure<ReviewOptions>(o =>
        {
            o.Mode = ReviewMode.On;
            o.ModeOverrides[User] = ReviewMode.Off;
        }));

        await AssertDirectAsync(host, User);
    }
}
