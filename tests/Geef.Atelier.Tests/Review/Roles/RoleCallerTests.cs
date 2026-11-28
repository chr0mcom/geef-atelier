using System.Net;
using System.Text;
using System.Text.Json;
using Geef.Atelier.Core.Configuration;
using Geef.Atelier.Core.Domain;
using Geef.Atelier.Core.Domain.Crew.Models;
using Geef.Atelier.Core.Domain.Crew.Profiles;
using Geef.Atelier.Infrastructure.Llm;
using Geef.Atelier.Infrastructure.Pipeline.Review;
using Geef.Atelier.Infrastructure.Pipeline.Review.Reviewers;
using Geef.Atelier.Infrastructure.Pricing;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Geef.Atelier.Tests.Review.Roles;

public sealed class RoleCallerTests
{
    private sealed record Answer(string Value);

    private static readonly RoleProfile Profile = new("requirements-review", "Rules", "d", "codex-cli", "gpt-sol-latest", null, ModelSlot.RequirementsReviewer);

    private const string Good = """{"value":"ok"}""";

    private static Answer? Parse(string json) =>
        JsonSerializer.Deserialize<Answer>(json, new JsonSerializerOptions(JsonSerializerDefaults.Web)) is { Value: not null } a ? a : null;

    private static RoleCall Call(TimeSpan? timeout = null, bool fallback = true) => new(Profile, ModelSlot.RequirementsReviewer, "system", "user",
        ReviewPromptText.Tool("check_requirements", "d", """{"type":"object"}"""), 6144, "low",
        timeout ?? TimeSpan.FromSeconds(150), TimeSpan.FromSeconds(90), 2, ActorType.Reviewer, fallback);

    private static ModelCallGate Gate() => new(Options.Create(new ReviewOptions()));

    private static (RoleCaller Caller, FakeBudget Budget, RunCostAccumulator Costs) Create(ILlmClient codex, ILlmClient claude,
        IModelCallGate? gate = null)
    {
        var budget = new FakeBudget();
        var costs = new RunCostAccumulator();
        var resolver = new ProviderResolver(new() { ["codex-cli"] = codex, ["claude-cli"] = claude });
        var caller = new RoleCaller(resolver, gate ?? Gate(), budget,
            (_, failed, _) => failed == "codex-cli" ? new ModelCandidate("claude-cli", "claude-sonnet-latest") : null,
            ModelDomain.General, null, costs, NullLogger<RoleCaller>.Instance);
        return (caller, budget, costs);
    }

    private static HttpRequestException Gateway(HttpStatusCode status, string code, string message) =>
        new HttpRequestException(message, null, status).WithErrorCode(code);

    [Fact]
    public async Task An_answer_needs_one_call_with_the_limit_and_the_headers_of_the_gateway()
    {
        var codex = ScriptedClient.Saying(Good);
        var (caller, budget, costs) = Create(codex, ScriptedClient.Saying(Good));

        var result = await caller.CallAsync(Call(), Parse, default);

        Assert.Equal(("ok", (string?)null, "codex-cli", "gpt-sol-latest", 1),
            (result.Value!.Value, result.ErrorCode, result.Provider, result.Model, result.Calls));
        var request = Assert.Single(codex.Requests);
        Assert.True(request.DisableFailover);
        Assert.Equal(145, request.ProxyTimeoutSeconds);
        Assert.Equal("low", request.ReasoningEffort);
        Assert.Equal(6144, request.MaxTokens);
        Assert.Equal("check_requirements", request.ResponseFormat!.SchemaName);
        Assert.Equal([(ModelSlot.RequirementsReviewer, "system".Length + "user".Length)], budget.Taken);
        var cost = Assert.Single(costs.Flush());
        Assert.Equal((2, ActorType.Reviewer, "requirements-review"), (cost.IterationNumber, cost.ActorType, cost.ActorName));
    }

    public static TheoryData<string> Failures => new()
    {
        RoleErrorCodes.QueueTimeout, RoleErrorCodes.Timeout, RoleErrorCodes.Unreachable, RoleErrorCodes.Refusal,
        RoleErrorCodes.NoJson, RoleErrorCodes.UnusableJson,
    };

    private static ScriptedClient Failing(string code) => code switch
    {
        RoleErrorCodes.QueueTimeout => ScriptedClient.Throwing(Gateway(HttpStatusCode.GatewayTimeout, LlmApiError.CliTimeoutCode,
            "codex (waiting for a free slot) timed out after the caller's limit of 145 s")),
        RoleErrorCodes.Timeout => ScriptedClient.Throwing(Gateway(HttpStatusCode.GatewayTimeout, LlmApiError.CliTimeoutCode,
            "codex timed out after the caller's limit of 145 s")),
        RoleErrorCodes.Unreachable => ScriptedClient.Throwing(Gateway(HttpStatusCode.ServiceUnavailable, LlmApiError.BackendUnavailableCode, "down")),
        RoleErrorCodes.Refusal => ScriptedClient.Saying(string.Empty, "Could not produce valid structured output"),
        RoleErrorCodes.NoJson => ScriptedClient.Saying("I would rather not."),
        _ => ScriptedClient.Saying("""{"other":1}"""),
    };

    [Theory]
    [MemberData(nameof(Failures))]
    public async Task Every_failure_gets_one_second_attempt_at_the_other_provider(string code)
    {
        var codex = Failing(code);
        var claude = ScriptedClient.Saying(Good);
        var (caller, budget, _) = Create(codex, claude);

        var result = await caller.CallAsync(Call(), Parse, default);

        Assert.Equal(("ok", "claude-cli", "claude-sonnet-latest", 2), (result.Value!.Value, result.Provider, result.Model, result.Calls));
        Assert.Single(codex.Requests);
        Assert.Equal(85, Assert.Single(claude.Requests).ProxyTimeoutSeconds);
        Assert.Equal(2, budget.ModelCalls);
    }

    [Theory]
    [MemberData(nameof(Failures))]
    public async Task Without_a_second_attempt_the_code_says_what_failed(string code)
    {
        var claude = ScriptedClient.Saying(Good);
        var (caller, _, _) = Create(Failing(code), claude);

        var result = await caller.CallAsync(Call(fallback: false), Parse, default);

        Assert.Equal((code, 1, "codex-cli"), (result.ErrorCode, result.Calls, result.Provider));
        Assert.Empty(claude.Requests);
    }

    [Fact]
    public async Task When_both_fail_there_is_no_third_call_and_the_last_code_counts()
    {
        var (caller, budget, _) = Create(Failing(RoleErrorCodes.NoJson), Failing(RoleErrorCodes.Refusal));

        var result = await caller.CallAsync(Call(), Parse, default);

        Assert.Equal((RoleErrorCodes.Refusal, 2, "claude-cli"), (result.ErrorCode, result.Calls, result.Provider));
        Assert.Equal(2, budget.ModelCalls);
    }

    [Fact]
    public async Task A_parser_that_throws_makes_the_answer_unusable()
    {
        var (caller, _, _) = Create(ScriptedClient.Saying(Good), ScriptedClient.Saying(Good));

        var result = await caller.CallAsync<Answer>(Call(fallback: false), _ => throw new InvalidOperationException(), default);

        Assert.Equal(RoleErrorCodes.UnusableJson, result.ErrorCode);
    }

    [Fact]
    public async Task Without_budget_or_time_nothing_is_sent()
    {
        var codex = ScriptedClient.Saying(Good);
        var (caller, budget, _) = Create(codex, codex);
        budget.Refuse = true;
        Assert.Equal((RoleErrorCodes.Budget, 0), Outcome(await caller.CallAsync(Call(), Parse, default)));

        budget.Refuse = false;
        budget.Left = TimeSpan.Zero;
        Assert.Equal((RoleErrorCodes.OutOfTime, 0), Outcome(await caller.CallAsync(Call(), Parse, default)));
        Assert.Empty(codex.Requests);

        static (string?, int) Outcome(RoleResult<Answer> r) => (r.ErrorCode, r.Calls);
    }

    [Fact]
    public async Task The_remaining_time_cuts_the_limit_of_the_call()
    {
        var codex = ScriptedClient.Saying(Good);
        var (caller, budget, _) = Create(codex, codex);
        budget.Left = TimeSpan.FromSeconds(40);

        await caller.CallAsync(Call(), Parse, default);

        Assert.Equal(35, Assert.Single(codex.Requests).ProxyTimeoutSeconds);
    }

    [Fact]
    public async Task A_gate_that_stays_full_is_a_queue_timeout_and_the_other_provider_takes_over()
    {
        var gate = Gate();
        using var held = await gate.EnterAsync("codex-cli", TimeSpan.Zero, default);
        var codex = ScriptedClient.Saying(Good);
        var claude = ScriptedClient.Saying(Good);
        var (caller, budget, _) = Create(codex, claude, gate);
        budget.Left = TimeSpan.FromMilliseconds(5200);

        var result = await caller.CallAsync(Call(), Parse, default);

        Assert.Equal(("ok", "claude-cli", 1), (result.Value!.Value, result.Provider, result.Calls));
        Assert.Empty(codex.Requests);
    }

    [Fact]
    public async Task The_time_limit_starts_after_the_gate()
    {
        var gate = Gate();
        var held = await gate.EnterAsync("codex-cli", TimeSpan.Zero, default);
        var slow = new ScriptedClient(async (_, ct) =>
        {
            await Task.Delay(TimeSpan.FromMilliseconds(100), ct);
            return ScriptedClient.Response(Good);
        });
        var (caller, _, _) = Create(slow, slow, gate);

        var running = caller.CallAsync(Call(timeout: TimeSpan.FromSeconds(1), fallback: false), Parse, default);
        await Task.Delay(TimeSpan.FromMilliseconds(1300));
        Assert.False(running.IsCompleted);
        held!.Dispose();

        Assert.Equal("ok", (await running).Value?.Value);
    }

    [Fact]
    public async Task The_own_time_limit_is_a_timeout()
    {
        var hanging = new ScriptedClient(async (_, ct) =>
        {
            await Task.Delay(Timeout.Infinite, ct);
            return ScriptedClient.Response(Good);
        });
        var (caller, _, _) = Create(hanging, hanging);

        var result = await caller.CallAsync(Call(timeout: TimeSpan.FromMilliseconds(100), fallback: false), Parse, default);

        Assert.Equal(RoleErrorCodes.Timeout, result.ErrorCode);
    }

    [Fact]
    public async Task Only_the_cancellation_of_the_run_is_thrown()
    {
        using var run = new CancellationTokenSource();
        var cancelling = new ScriptedClient(async (_, ct) =>
        {
            await run.CancelAsync();
            ct.ThrowIfCancellationRequested();
            return ScriptedClient.Response(Good);
        });
        var (caller, _, _) = Create(cancelling, cancelling);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => caller.CallAsync(Call(), Parse, run.Token));
    }

    private sealed class Handler(HttpStatusCode status, string body) : HttpMessageHandler
    {
        public List<HttpRequestMessage> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
        }
    }

    [Fact]
    public async Task Over_http_both_headers_go_out_and_the_queue_message_of_the_gateway_is_recognised()
    {
        var handler = new Handler(HttpStatusCode.GatewayTimeout,
            """{"error":{"message":"codex (waiting for a free slot) timed out after the caller's limit of 145 s","type":"api_error","code":"cli_timeout"}}""");
        var codex = new OpenAiCompatibleClient(new HttpClient(handler), "http://gateway.test.invalid/v1/codex", "k");
        var (caller, _, _) = Create(codex, ScriptedClient.Saying(Good));

        var result = await caller.CallAsync(Call(fallback: false), Parse, default);

        Assert.Equal(RoleErrorCodes.QueueTimeout, result.ErrorCode);
        var sent = Assert.Single(handler.Requests);
        Assert.Equal(["same-model"], sent.Headers.GetValues("x-cli-proxy-failover"));
        Assert.Equal(["145"], sent.Headers.GetValues("x-cli-proxy-timeout-seconds"));
    }
}
