using Geef.Atelier.Core.Domain.Crew.Models;
using Geef.Atelier.Infrastructure.Llm;
using Geef.Atelier.Tests.EndToEnd.Fakes;
using Geef.Atelier.Tests.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace Geef.Atelier.Tests.EndToEnd;

/// <summary>
/// The outer boundary of the end-to-end host for the style edit: the named client <c>llm-style</c> ends in the style handler of
/// the scripted endpoint, and OpenRouter has the invented key of the host.
/// </summary>
[Collection(EndToEndCollection.Name)]
[Trait("Category", "EndToEnd")]
public sealed class AtelierEndToEndHostStyleClientTests(PostgresFixture postgres)
{
    [Fact]
    public async Task The_style_client_reaches_the_scripted_style_editor_and_openrouter_has_the_test_key()
    {
        await using var host = await AtelierEndToEndHost.StartAsync(postgres);
        var request = new LlmRequest { Model = ModelMatrix.StyleEditorModel, SystemPrompt = "system", UserPrompt = "<text>\nA.\n</text>" };

        var style = new OpenAiCompatibleClient(
            host.Services.GetRequiredService<IHttpClientFactory>().CreateClient(HttpClientNames.LlmStyle),
            "https://openrouter.ai/api/v1", ScriptedLlmEndpoint.OpenRouterKey);
        var styled = await style.CompleteAsync(request, CancellationToken.None);
        var (resolved, model, _) = host.Services.GetRequiredService<ILlmClientResolver>().ForProfile(ModelMatrix.OpenRouter, "e2e/some-model", null);
        await resolved.CompleteAsync(request with { Model = model }, CancellationToken.None);

        Assert.StartsWith("Einordnung: ", styled.Text, StringComparison.Ordinal);
        var onStyle = Assert.Single(host.Llm.CallsOn(HttpClientNames.LlmStyle));
        Assert.Equal(LlmRole.StyleEditor, onStyle.Role);
        var onLlm = Assert.Single(host.Llm.CallsOn(HttpClientNames.Llm));
        Assert.Equal($"Bearer {ScriptedLlmEndpoint.OpenRouterKey}", onLlm.Header("Authorization"));
        Assert.DoesNotContain(host.External.All, c => c.Client.StartsWith(AtelierEndToEndHost.BlockedClientLabel, StringComparison.Ordinal));
    }
}
