using Geef.Atelier.Core.Configuration;
using Geef.Atelier.Core.Domain.Crew;
using Geef.Atelier.Core.Domain.Crew.Models;
using Geef.Atelier.Core.Domain.Crew.Profiles;
using Geef.Atelier.Core.Domain.FactCheck;
using Geef.Atelier.Infrastructure.Llm;
using Geef.Atelier.Infrastructure.Pipeline.Direct.FactCheck;
using Geef.Atelier.Infrastructure.Pipeline.Review;
using Geef.Atelier.Infrastructure.Pipeline.Review.Reviewers;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Geef.Atelier.Tests.Review.Roles;

public sealed class GatedFactCheckerTests
{
    private static readonly ReviewerProfile Profile = SystemCrew.SourceFactCheckProfile with { Provider = "codex-cli" };

    private sealed class Inner(Func<TimeSpan, FactCheckCall> answer) : IFactChecker
    {
        public List<TimeSpan> Limits { get; } = [];

        public Task<FactCheckCall> CheckAsync(FactMaterial material, string draft, ReviewerProfile profile, TimeSpan timeout, int iteration, CancellationToken ct)
        {
            Limits.Add(timeout);
            return Task.FromResult(answer(timeout));
        }
    }

    private static FactCheckCall Answered() => new([], "{}", 1, "m", null);

    private static ModelCallGate Gate() => new(Options.Create(new ReviewOptions()));

    private static Task<FactCheckCall> Check(GatedFactChecker checker) =>
        checker.CheckAsync(RolesTestKit.Material(), "Text.", Profile, TimeSpan.FromSeconds(90), 1, default);

    [Fact]
    public async Task A_call_takes_a_slot_and_budget_and_frees_the_slot()
    {
        var gate = Gate();
        var budget = new FakeBudget();
        var inner = new Inner(_ => Answered());

        var call = await Check(new GatedFactChecker(inner, gate, budget));

        Assert.Null(call.ErrorCode);
        Assert.Equal([TimeSpan.FromSeconds(90)], inner.Limits);
        Assert.Equal([(ModelSlot.FactReviewer,
            FactCheckPrompts.System.Length + FactCheckPrompts.User(RolesTestKit.Material(), "Text.").Length)], budget.Taken);
        Assert.NotNull(await gate.EnterAsync("codex-cli", TimeSpan.Zero, default));
    }

    [Fact]
    public async Task A_full_gate_lets_the_other_provider_take_over()
    {
        var gate = Gate();
        using var held = await gate.EnterAsync("codex-cli", TimeSpan.Zero, default);
        var inner = new Inner(_ => Answered());

        var call = await Check(new GatedFactChecker(inner, gate, new FakeBudget { Left = TimeSpan.FromMilliseconds(5100) }));

        Assert.Equal(LlmApiError.BackendUnavailableCode, call.ErrorCode);
        Assert.True(LlmFactChecker.IsUnavailable(call.ErrorCode));
        Assert.Empty(inner.Limits);
    }

    [Fact]
    public async Task The_fact_check_never_sees_a_queue_timeout_of_the_gateway_and_does_not_take_the_model_for_hanging()
    {
        var inner = new Inner(_ => new FactCheckCall(null, null, 1, Profile.Model, LlmFactChecker.TimeoutCode, Queued: true));
        var checker = new GatedFactChecker(inner, Gate(), new FakeBudget());
        var ledger = new FactCheckLedger();
        var other = new ReviewerProfile("x", "x", "x", "x", "claude-cli", "claude-sonnet-latest", null, true);
        var reviewer = new SourceFactCheckReviewer(Profile, checker, ledger, _ => other, new DirectOptions(), Guid.NewGuid(), NullLogger.Instance);
        var context = RolesTestKit.Context(1, "Text.").Set(Geef.Atelier.Infrastructure.Pipeline.AtelierContextKeys.FactCheckMode, FactCheckMode.Report);

        await Assert.ThrowsAsync<FactCheckFailedException>(() => reviewer.ReviewAsync(context, default));

        Assert.Equal(2, inner.Limits.Count);
        Assert.False(ledger.HasHung(Profile.Model));
    }

    [Fact]
    public async Task A_real_time_limit_stays_a_timeout()
    {
        var inner = new Inner(_ => new FactCheckCall(null, null, 1, "m", LlmFactChecker.TimeoutCode));

        var call = await Check(new GatedFactChecker(inner, Gate(), new FakeBudget()));

        Assert.Equal(LlmFactChecker.TimeoutCode, call.ErrorCode);
    }

    [Theory]
    [InlineData(true, 600, RoleErrorCodes.Budget)]
    [InlineData(false, 0, RoleErrorCodes.OutOfTime)]
    public async Task Without_budget_or_time_nothing_is_called_and_no_second_attempt_is_asked_for(bool refuse, int seconds, string code)
    {
        var inner = new Inner(_ => Answered());

        var call = await Check(new GatedFactChecker(inner, Gate(), new FakeBudget { Refuse = refuse, Left = TimeSpan.FromSeconds(seconds) }));

        Assert.Equal(code, call.ErrorCode);
        Assert.False(LlmFactChecker.IsUnavailable(call.ErrorCode));
        Assert.Empty(inner.Limits);
    }

    [Fact]
    public async Task The_remaining_time_cuts_the_limit()
    {
        var inner = new Inner(_ => Answered());

        await Check(new GatedFactChecker(inner, Gate(), new FakeBudget { Left = TimeSpan.FromSeconds(30) }));

        Assert.Equal([TimeSpan.FromSeconds(30)], inner.Limits);
    }

    private sealed class QueueAnswer : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.GatewayTimeout)
            {
                Content = new StringContent(
                    """{"error":{"message":"codex (waiting for a free slot) timed out after the caller's limit of 85 s","type":"api_error","code":"cli_timeout"}}"""),
            });
    }

    [Fact]
    public async Task The_fact_check_client_keeps_its_code_and_marks_a_queue_timeout_of_the_gateway()
    {
        var client = new OpenAiCompatibleClient(new HttpClient(new QueueAnswer()), "http://gateway.test.invalid/v1/codex", "k");
        var checker = new LlmFactChecker(new ProviderResolver(new() { ["codex-cli"] = client }), new DirectOptions(), null, null,
            NullLogger<LlmFactChecker>.Instance);

        var call = await checker.CheckAsync(RolesTestKit.Material(), "Text.", Profile, TimeSpan.FromSeconds(90), 1, default);

        Assert.Equal((LlmFactChecker.TimeoutCode, true), (call.ErrorCode, call.Queued));
    }
}
