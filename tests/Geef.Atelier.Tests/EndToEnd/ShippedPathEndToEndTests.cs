using System.Text.Json;
using Geef.Atelier.Core.Configuration;
using Geef.Atelier.Core.Domain;
using Geef.Atelier.Core.Domain.Crew;
using Geef.Atelier.Core.Domain.Intake;
using Geef.Atelier.Infrastructure.Llm;
using Geef.Atelier.Tests.EndToEnd.Fakes;
using Geef.Atelier.Tests.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace Geef.Atelier.Tests.EndToEnd;

/// <summary>
/// The shipped settings without a word about the review rounds, over the real wiring: an AI assistant places an order and gets the
/// checked and edited text with <c>review</c>, and answers given before writing reach the planning advisor and the writer.
/// </summary>
[Collection(EndToEndCollection.Name)]
[Trait("Category", "EndToEnd")]
public sealed class ShippedPathEndToEndTests(PostgresFixture postgres)
{
    private const string Clarification =
        """{"text_type":"Einladung","language":"de","understanding":"Eine Einladung zum Sommerfest des Teams.","is_revision":false,"revision_file":null,"length_scale":"standard","gaps":[{"topic":"length","resolution":"ask","user_can_know":true,"web_researchable":false,"impact":"high","assumption":"Kurz","confidence":"unsure","question":null}],"research_topics":[]}""";

    [Fact]
    public async Task With_the_shipped_settings_an_assistant_gets_a_checked_and_edited_text_with_its_review()
    {
        await using var host = await AtelierEndToEndHost.StartAsync(postgres);

        var submitted = await host.CallMcpToolAsync("submit_order", new { request = ReviewedEndToEnd.Request });
        host.ReleaseOrchestrator();
        var orderId = submitted.GetProperty("orderId").GetString()!;
        var run = await FinishedRunAsync(host, orderId);

        Assert.Equal(SystemCrew.ReviewedTemplateName, CrewSnapshot.DeserializeForRun(run.CrewSnapshot).TemplateName);
        var result = await host.CallMcpToolAsync("get_order_result", new { orderId });
        var review = result.GetProperty("review");
        Assert.Equal("applied", review.GetProperty("styleEdit").GetString());
        Assert.True(review.GetProperty("wordsAfterStyleEdit").GetInt32() < review.GetProperty("wordsBeforeStyleEdit").GetInt32(), review.ToString());
        Assert.Equal((2, 2), (review.GetProperty("versionsWritten").GetInt32(), review.GetProperty("deliveredVersion").GetInt32()));
        Assert.Equal("clean", review.GetProperty("stop").GetString());
        Assert.True(review.GetProperty("modelCalls").GetInt32() >= 7, review.ToString());
        Assert.Equal(run.FinalText, result.GetProperty("text").GetString());
        Assert.NotEmpty(host.Llm.CallsOn(HttpClientNames.LlmStyle));
    }

    [Fact]
    public async Task On_the_shipped_path_the_answers_given_before_writing_reach_the_planning_advisor_and_the_writer()
    {
        await using var host = await AtelierEndToEndHost.StartAsync(postgres, services =>
        {
            services.PostConfigure<OrderOptions>(o => o.IntakeMode = IntakeMode.On);
            services.PostConfigure<IntakeOptions>(o => o.PollInterval = TimeSpan.FromMilliseconds(200));
        });
        host.Script.EnqueueClarifierJson(Clarification);

        var submitted = await host.CallMcpToolAsync("submit_order", new { request = "Schreib eine Einladung zum Sommerfest." });
        host.ReleaseOrchestrator();
        var orderId = submitted.GetProperty("orderId").GetString()!;
        Assert.Equal("needs_input", submitted.GetProperty("state").GetString());
        await host.CallMcpToolAsync("answer_order", new
        {
            orderId,
            answers = new[] { new { questionId = "length", optionId = "short", origin = "user" } },
        });
        var run = await FinishedRunAsync(host, orderId);

        Assert.Equal(SystemCrew.ReviewedTemplateName, run.CrewTemplateName);
        Assert.Contains("Kurz (etwa 150 Wörter)", Assert.Single(host.Llm.CallsFor(LlmRole.StrategyAdvisor)).UserPrompt, StringComparison.Ordinal);
        Assert.Contains("Kurz (etwa 150 Wörter)", host.Llm.CallsFor(LlmRole.Executor).First().UserPrompt, StringComparison.Ordinal);
        var result = await host.CallMcpToolAsync("get_order_result", new { orderId });
        Assert.Equal(JsonValueKind.Object, result.GetProperty("review").ValueKind);
    }

    private static async Task<RunEntity> FinishedRunAsync(AtelierEndToEndHost host, string orderId)
    {
        await host.WaitForOrderFinishedAsync(Guid.Parse(orderId));
        return await host.LatestRunAsync(Guid.Parse(orderId));
    }
}
