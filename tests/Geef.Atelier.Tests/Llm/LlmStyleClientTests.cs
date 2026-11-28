using System.Net;
using System.Text;
using System.Text.Json;
using Geef.Atelier.Application.Providers;
using Geef.Atelier.Core.Domain.Crew.Models;
using Geef.Atelier.Infrastructure.Llm;
using Geef.Atelier.Tests.Domain.Crew;
using Geef.Atelier.Tests.EndToEnd.Fakes;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Geef.Atelier.Tests.Llm;

/// <summary>
/// The request fields of the final style edit towards OpenRouter, the answer fields it reads, and its own client <c>llm-style</c>,
/// which never repeats a request.
/// </summary>
public sealed class LlmStyleClientTests
{
    private const string Answer =
        """{"choices":[{"message":{"role":"assistant","content":"ok"},"finish_reason":"stop"}],"usage":{"prompt_tokens":1,"completion_tokens":1}}""";

    [Fact]
    public async Task The_request_carries_the_provider_rules_the_reasoning_effort_and_asks_for_the_cost()
    {
        var (provider, requests) = Host(_ => Reply(HttpStatusCode.OK, Answer));
        await using var _ = provider;

        await StyleClient(provider).CompleteAsync(StyleRequest(), CancellationToken.None);

        var sent = Assert.Single(requests);
        Assert.Equal("https://openrouter.test.invalid/api/v1/chat/completions", sent.Url);
        using var body = JsonDocument.Parse(sent.Body);
        var root = body.RootElement;
        Assert.Equal(ModelMatrix.StyleEditorModel, root.GetProperty("model").GetString());
        Assert.Equal("high", root.GetProperty("reasoning_effort").GetString());
        var routing = root.GetProperty("provider");
        Assert.Equal(["deepinfra", "fireworks"], routing.GetProperty("only").EnumerateArray().Select(e => e.GetString()));
        Assert.True(routing.GetProperty("allow_fallbacks").GetBoolean());
        Assert.True(routing.GetProperty("zdr").GetBoolean());
        Assert.Equal("deny", routing.GetProperty("data_collection").GetString());
        Assert.True(root.GetProperty("usage").GetProperty("include").GetBoolean());
    }

    [Fact]
    public void Without_the_new_fields_the_request_stays_as_before()
    {
        var body = OpenAiMessageFormat.SerializeRequest(new LlmRequest { Model = "m", SystemPrompt = "s", UserPrompt = "u", MaxTokens = 10 });

        Assert.Equal(
            """{"model":"m","messages":[{"role":"system","content":"s"},{"role":"user","content":"u"}],"max_tokens":10}""",
            body);
    }

    [Fact]
    public void A_missing_data_collection_rule_is_not_sent()
    {
        var body = OpenAiMessageFormat.SerializeRequest(StyleRequest() with
        {
            ProviderPreferences = new LlmProviderPreferences(["reka"], false, false, null),
        });

        using var json = JsonDocument.Parse(body);
        var routing = json.RootElement.GetProperty("provider");
        Assert.False(routing.TryGetProperty("data_collection", out var _));
        Assert.False(routing.GetProperty("allow_fallbacks").GetBoolean());
        Assert.False(routing.GetProperty("zdr").GetBoolean());
    }

    [Fact]
    public void The_answer_gives_the_provider_the_cost_and_a_refusal()
    {
        var response = OpenAiMessageFormat.DeserializeResponse(
            """{"provider":"Fireworks","choices":[{"message":{"content":null,"refusal":"schema mismatch"},"finish_reason":"stop"}],"usage":{"prompt_tokens":5,"completion_tokens":7,"cost":0.0123}}""");

        Assert.Equal("Fireworks", response.Provider);
        Assert.Equal(0.0123m, response.CostUsd);
        Assert.Equal("schema mismatch", response.Refusal);
        Assert.Equal(string.Empty, response.Text);
    }

    [Theory]
    [InlineData(Answer)]
    [InlineData("""{"provider":{"name":"x"},"choices":[{"message":{"content":"ok","refusal":null},"finish_reason":"stop"}],"usage":{"cost":"free"}}""")]
    [InlineData("""{"provider":"","choices":[{"message":{"content":"ok","refusal":""},"finish_reason":"stop"}],"usage":{"cost":null}}""")]
    public void Missing_or_unexpected_new_answer_fields_read_as_not_reported(string json)
    {
        var response = OpenAiMessageFormat.DeserializeResponse(json);

        Assert.Null(response.Provider);
        Assert.Null(response.CostUsd);
        Assert.Null(response.Refusal);
        Assert.Equal("ok", response.Text);
    }

    [Theory]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    [InlineData(HttpStatusCode.PaymentRequired)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.BadGateway)]
    [InlineData(HttpStatusCode.GatewayTimeout)]
    public async Task A_failed_style_call_is_exactly_one_request(HttpStatusCode status)
    {
        var (provider, requests) = Host(_ => Reply(status, """{"error":{"message":"no","code":402}}"""));
        await using var _ = provider;

        var error = await Assert.ThrowsAsync<HttpRequestException>(() =>
            StyleClient(provider).CompleteAsync(StyleRequest(), CancellationToken.None));

        Assert.Equal(status, error.StatusCode);
        Assert.Single(requests);
    }

    [Fact]
    public async Task The_shared_client_repeats_the_same_failure_so_the_test_can_see_a_repetition()
    {
        var (provider, requests) = Host(_ => Reply(HttpStatusCode.ServiceUnavailable, "{}"));
        await using var _ = provider;
        var client = provider.GetRequiredService<ILlmClientResolver>().ForProfile("openrouter", ModelMatrix.StyleEditorModel, 100).Client;

        await Assert.ThrowsAsync<HttpRequestException>(() => client.CompleteAsync(StyleRequest(), CancellationToken.None));

        Assert.Equal(3, requests.Count);
    }

    [Fact]
    public async Task Many_failures_do_not_open_a_breaker_for_the_next_style_call()
    {
        var calls = 0;
        var (provider, requests) = Host(_ => ++calls <= 120 ? Reply(HttpStatusCode.ServiceUnavailable, "{}") : Reply(HttpStatusCode.OK, Answer));
        await using var _ = provider;
        var client = StyleClient(provider);

        for (var i = 0; i < 120; i++)
            await Assert.ThrowsAsync<HttpRequestException>(() => client.CompleteAsync(StyleRequest(), CancellationToken.None));
        var response = await client.CompleteAsync(StyleRequest(), CancellationToken.None);

        Assert.Equal("ok", response.Text);
        Assert.Equal(121, requests.Count);
    }

    [Fact]
    public async Task The_time_limit_of_a_request_ends_it_after_one_attempt()
    {
        var (provider, requests) = Host(async ct =>
        {
            await Task.Delay(TimeSpan.FromSeconds(30), ct);
            return await Reply(HttpStatusCode.OK, Answer);
        });
        await using var _ = provider;
        using var limit = new CancellationTokenSource(TimeSpan.FromMilliseconds(200));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => StyleClient(provider).CompleteAsync(StyleRequest(), limit.Token));

        Assert.Single(requests);
    }

    [Theory]
    [InlineData(null, 14 * 60 + 30)]
    [InlineData("00:20:00", 20 * 60 + 30)]
    public async Task The_transport_cap_of_the_style_client_sits_above_all_style_calls_together(string? totalTimeLimit, int seconds)
    {
        var (provider, _) = Host(_ => Reply(HttpStatusCode.OK, Answer), totalTimeLimit);
        await using var __ = provider;

        var http = provider.GetRequiredService<IHttpClientFactory>().CreateClient(HttpClientNames.LlmStyle);

        Assert.Equal(TimeSpan.FromSeconds(seconds), http.Timeout);
        Assert.Equal("Geef.Atelier", Assert.Single(http.DefaultRequestHeaders.GetValues("X-Title")));
    }

    [Fact]
    public async Task The_resolver_keeps_one_client_per_provider_and_named_client()
    {
        var (provider, _) = Host(_ => Reply(HttpStatusCode.OK, Answer));
        await using var __ = provider;
        var resolver = provider.GetRequiredService<ILlmClientResolver>();

        var shared = resolver.ForProfile("openrouter", "m", null).Client;
        var sharedByName = resolver.ForProfile("OpenRouter", "m", null, HttpClientNames.Llm).Client;
        var style = resolver.ForProfile("openrouter", "m", null, HttpClientNames.LlmStyle).Client;
        var styleAgain = resolver.ForProfile("openrouter", "other", 5, HttpClientNames.LlmStyle).Client;

        Assert.Same(shared, sharedByName);
        Assert.Same(style, styleAgain);
        Assert.NotSame(shared, style);
    }

    private static LlmRequest StyleRequest() => new()
    {
        Model = ModelMatrix.StyleEditorModel,
        SystemPrompt = "s",
        UserPrompt = "u",
        MaxTokens = 24_000,
        ReasoningEffort = "high",
        ProviderPreferences = new LlmProviderPreferences(["deepinfra", "fireworks"], true, true, "deny"),
        IncludeUsage = true,
    };

    private static ILlmClient StyleClient(IServiceProvider provider) =>
        provider.GetRequiredService<ILlmClientResolver>()
            .ForProfile("openrouter", ModelMatrix.StyleEditorModel, 24_000, HttpClientNames.LlmStyle).Client;

    private static Task<HttpResponseMessage> Reply(HttpStatusCode status, string body) =>
        Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") });

    private static (ServiceProvider Provider, List<(string Url, string Body)> Requests) Host(
        Func<CancellationToken, Task<HttpResponseMessage>> respond, string? totalTimeLimit = null)
    {
        var requests = new List<(string, string)>();
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Llm:ProvidersFallback:openrouter:Endpoint"] = "https://openrouter.test.invalid/api/v1",
                ["Llm:ProvidersFallback:openrouter:ApiKey"] = "test-key",
                ["StylePass:TotalTimeLimit"] = totalTimeLimit,
            }.Where(p => p.Value is not null))
            .Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IProviderService>(new FakeProviderService(null));
        services.Configure<Geef.Atelier.Core.Configuration.StylePassOptions>(configuration.GetSection("StylePass"));
        services.AddLlmClient(configuration).AddStandardResilienceHandler(o =>
        {
            o.Retry.MaxRetryAttempts = 2;
            o.Retry.Delay = TimeSpan.FromMilliseconds(1);
            o.Retry.ShouldHandle = args => ValueTask.FromResult(
                LlmHttpRetry.MayRetry(args.Outcome.Result)
                && Microsoft.Extensions.Http.Resilience.HttpClientResiliencePredicates.IsTransient(args.Outcome));
        });
        foreach (var name in new[] { HttpClientNames.Llm, HttpClientNames.LlmStyle })
        {
            services.AddHttpClient(name).ConfigurePrimaryHttpMessageHandler(() => new StubHttpMessageHandler(async (request, ct) =>
            {
                requests.Add((request.RequestUri!.ToString(), await request.Content!.ReadAsStringAsync(ct)));
                return await respond(ct);
            }));
        }

        return (services.BuildServiceProvider(), requests);
    }
}
