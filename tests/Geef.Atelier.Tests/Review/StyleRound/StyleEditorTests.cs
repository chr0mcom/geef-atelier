using System.Net;
using Geef.Atelier.Core.Configuration;
using Geef.Atelier.Core.Domain;
using Geef.Atelier.Core.Domain.Crew.Models;
using Geef.Atelier.Core.Domain.Review.Style;
using Geef.Atelier.Infrastructure.Llm;
using Geef.Atelier.Infrastructure.Pipeline.Review;
using Geef.Atelier.Infrastructure.Pipeline.Review.Style;
using static Geef.Atelier.Tests.Review.StyleRound.StyleRoundDoubles;

namespace Geef.Atelier.Tests.Review.StyleRound;

/// <summary>The style editor against a scripted client; needs the rules of the envelope and the splitter.</summary>
public sealed class StyleEditorTests
{
    private const string Champion = "Es ist wichtig zu beachten, dass die Miete auf 775 Euro steigt.\n\nZögern Sie nicht, uns zu fragen.";
    private const string Edited = "Die Miete steigt auf 775 Euro.\n\nFragen Sie uns.";

    private static FakeStyleLedger Ledger(string champion = Champion) => new() { ChampionText = champion };

    [Fact]
    public async Task The_whole_text_goes_to_Kimi_over_the_client_without_retries()
    {
        var ledger = Ledger();
        var client = new ScriptedStyleClient((_, _) => Answer(Envelope(Edited)));
        var resolver = new FakeStyleResolver(client);
        var budget = new FakeBudget();
        var gate = new FakeGate();
        var costs = new RecordingCosts();
        var other = EditorProfile with { Provider = ModelMatrix.ClaudeCli, Model = "claude-opus-latest" };

        var attempt = await Editor(ledger, client, budget, gate, costs: costs, profile: other, resolver: resolver)
            .EditAsync(Input(), default);

        var resolved = Assert.Single(resolver.Resolved);
        Assert.Equal(("openrouter", "moonshotai/kimi-k3.1-pro", "llm-style"), (resolved.Provider, resolved.Model, resolved.HttpClient));
        var request = Assert.Single(client.Requests);
        Assert.Equal("moonshotai/kimi-k3.1-pro", request.Model);
        Assert.Equal(StylePassEnvelope.SplitPrompt(StyleEditor.PromptFile).System, request.SystemPrompt);
        Assert.Contains(Champion, request.UserPrompt, StringComparison.Ordinal);
        Assert.Contains("<textsorte>Geschäftsbrief</textsorte>", request.UserPrompt, StringComparison.Ordinal);
        Assert.Equal("high", request.ReasoningEffort);
        Assert.Equal(24_000, request.MaxTokens);
        Assert.True(request.IncludeUsage);
        Assert.False(request.DisableFailover);
        Assert.Null(request.ProxyTimeoutSeconds);
        Assert.Null(request.Tools);
        Assert.Null(request.ResponseFormat);
        var provider = request.ProviderPreferences!;
        Assert.Equal(StylePassOptions.DefaultProviders, provider.Only);
        Assert.Equal((true, true, "deny"), (provider.AllowFallbacks, provider.Zdr, provider.DataCollection));

        Assert.Equal(StyleCallOutcome.Answered, attempt.Outcome);
        Assert.Equal(Edited, attempt.Edited);
        Assert.Equal([Champion], attempt.OriginalPieces);
        Assert.Equal([Edited], attempt.EditedPieces);
        Assert.Equal((1, 0, "Morph", 0.02m), (attempt.Calls, attempt.PiecesNotEdited, attempt.Provider, attempt.CostUsd!.Value));
        Assert.StartsWith("Einordnung:", attempt.Classification, StringComparison.Ordinal);
        Assert.Same(attempt, Assert.Single(ledger.Attempts));
        Assert.Equal("lektorat-1", ledger.PromptVersions["lektorat"]);
        Assert.Equal(1, budget.StylePhaseStarts);
        var taken = Assert.Single(budget.Taken);
        Assert.Equal((ModelSlot.StyleEditor, request.SystemPrompt.Length + request.UserPrompt.Length), (taken.Slot, taken.Chars));
        Assert.Equal("openrouter", Assert.Single(gate.Entries).Provider);
        Assert.Equal(0, gate.Inside);

        var cost = Assert.Single(costs.Flush());
        Assert.Equal((ActorType.StyleEditor, "style-editor", 3, "openrouter"),
            (cost.ActorType, cost.ActorName, cost.IterationNumber, cost.ProviderName));
        Assert.Equal(0.018m, cost.CostEur);
        Assert.Equal(2000, cost.ReasoningTokens);
    }

    [Theory]
    [InlineData(500, 24_000)]
    [InlineData(10_000, 30_000)]
    [InlineData(60_000, 64_000)]
    public void The_output_limit_follows_the_length(int chars, int expected) =>
        Assert.Equal(expected, StyleEditor.MaxTokensFor(chars, new StylePassOptions()));

    [Fact]
    public async Task Without_a_reported_cost_the_price_table_counts()
    {
        var costs = new RecordingCosts();
        var client = new ScriptedStyleClient((_, _) => Answer(Envelope(Edited), provider: null, costUsd: null));

        var attempt = await Editor(Ledger(), client, costs: costs).EditAsync(Input(), default);

        Assert.Null(attempt.CostUsd);
        Assert.Null(attempt.Provider);
        Assert.Equal(0.5m, Assert.Single(costs.Flush()).CostEur);
    }

    [Fact]
    public async Task An_answer_with_the_same_wording_is_the_original()
    {
        var client = new ScriptedStyleClient((_, _) => Answer(Envelope(Champion)));

        var attempt = await Editor(Ledger(Champion + "\n"), client).EditAsync(Input(), default);

        Assert.Equal(Champion + "\n", attempt.Edited);
        Assert.Equal(attempt.OriginalPieces, attempt.EditedPieces);
    }

    [Fact]
    public async Task Without_credit_there_is_one_request_and_no_second_try()
    {
        var client = new ScriptedStyleClient((_, _) =>
            throw new HttpRequestException("in_flight_budget_exhausted", null, HttpStatusCode.PaymentRequired));
        var ledger = Ledger();

        var attempt = await Editor(ledger, client).EditAsync(Input(), default);

        Assert.Equal(StyleCallOutcome.NoCredit, attempt.Outcome);
        Assert.Single(client.Requests);
        Assert.Equal(1, attempt.Calls);
        Assert.Null(attempt.Edited);
        Assert.Empty(attempt.EditedPieces);
        Assert.Same(attempt, Assert.Single(ledger.Attempts));
    }

    [Theory]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    public async Task A_service_error_is_one_request_per_attempt(HttpStatusCode status)
    {
        var client = new ScriptedStyleClient((_, _) => throw new HttpRequestException("down", null, status));

        var attempt = await Editor(Ledger(), client).EditAsync(Input(), default);

        Assert.Equal(StyleCallOutcome.ServiceFailed, attempt.Outcome);
        Assert.Single(client.Requests);
    }

    [Theory]
    [InlineData("Hier ist der Text: " + Edited, "stop")]
    [InlineData("Einordnung: Brief\n---\n" + Edited, "length")]
    [InlineData("Einordnung: Brief\n---\n", "stop")]
    [InlineData("", "stop")]
    public async Task An_unreadable_or_cut_off_answer_is_a_service_failure(string text, string finish)
    {
        var costs = new RecordingCosts();
        var client = new ScriptedStyleClient((_, _) => Answer(text, finish));

        var attempt = await Editor(Ledger(), client, costs: costs).EditAsync(Input(), default);

        Assert.Equal(StyleCallOutcome.ServiceFailed, attempt.Outcome);
        Assert.Single(costs.Flush());
        Assert.Equal(0.02m, attempt.CostUsd);
    }

    [Fact]
    public async Task A_refusal_is_a_service_failure()
    {
        var client = new ScriptedStyleClient((_, _) => Answer(Envelope(Edited)) with { Refusal = "no" });

        Assert.Equal(StyleCallOutcome.ServiceFailed, (await Editor(Ledger(), client).EditAsync(Input(), default)).Outcome);
    }

    [Fact]
    public async Task A_gate_that_never_opens_leaves_the_text_out_of_time()
    {
        var client = new ScriptedStyleClient((_, _) => Answer(Envelope(Edited)));

        var attempt = await Editor(Ledger(), client, gate: new FakeGate { Full = true }).EditAsync(Input(), default);

        Assert.Equal(StyleCallOutcome.OutOfTime, attempt.Outcome);
        Assert.Empty(client.Requests);
        Assert.Equal(0, attempt.Calls);
    }

    [Fact]
    public async Task Without_time_left_no_call_is_made()
    {
        var client = new ScriptedStyleClient((_, _) => Answer(Envelope(Edited)));
        var budget = new FakeBudget { Left = () => TimeSpan.FromSeconds(5) };

        var attempt = await Editor(Ledger(), client, budget).EditAsync(Input(), default);

        Assert.Equal(StyleCallOutcome.OutOfTime, attempt.Outcome);
        Assert.Empty(client.Requests);
        Assert.Empty(budget.Taken);
    }

    [Fact]
    public async Task A_refused_budget_leaves_the_text_unedited()
    {
        var client = new ScriptedStyleClient((_, _) => Answer(Envelope(Edited)));

        var attempt = await Editor(Ledger(), client, new FakeBudget { Refuse = true }).EditAsync(Input(), default);

        Assert.Equal(StyleCallOutcome.OutOfTime, attempt.Outcome);
        Assert.Empty(client.Requests);
    }

    private static StylePassOptions CallLimitOf(TimeSpan limit) =>
        new() { BaseTimeout = limit, MaxTimeout = limit, TimeoutPer1000Chars = TimeSpan.Zero };

    [Fact]
    public async Task The_time_limit_of_the_call_starts_after_the_gate()
    {
        var budget = new FakeBudget();
        var gate = new FakeGate { BeforeEntry = ct => Task.Delay(TimeSpan.FromMilliseconds(900), ct) };
        var expiredAtTheCall = true;
        var client = new ScriptedStyleClient((_, _, ct) =>
        {
            expiredAtTheCall = ct.IsCancellationRequested;
            return Task.FromResult(Answer(Envelope(Edited)));
        });

        var attempt = await Editor(Ledger(), client, budget, gate, CallLimitOf(TimeSpan.FromMilliseconds(500)))
            .EditAsync(Input(), default);

        Assert.False(expiredAtTheCall);
        Assert.Equal(StyleCallOutcome.Answered, attempt.Outcome);
        Assert.Equal(TimeSpan.FromMinutes(14), Assert.Single(gate.Entries).MaxWait);
    }

    [Fact]
    public async Task A_call_that_runs_into_its_time_limit_is_a_service_failure()
    {
        var client = new ScriptedStyleClient(async (_, _, ct) =>
        {
            await Task.Delay(TimeSpan.FromSeconds(30), ct);
            return Answer(Envelope(Edited));
        });

        var attempt = await Editor(Ledger(), client, options: CallLimitOf(TimeSpan.FromMilliseconds(200))).EditAsync(Input(), default);

        Assert.Equal(StyleCallOutcome.ServiceFailed, attempt.Outcome);
        Assert.Single(client.Requests);
    }

    [Fact]
    public async Task The_cancellation_of_the_run_is_thrown()
    {
        using var run = new CancellationTokenSource();
        var client = new ScriptedStyleClient(async (_, _, ct) =>
        {
            await run.CancelAsync();
            ct.ThrowIfCancellationRequested();
            return Answer(Envelope(Edited));
        });
        var ledger = Ledger();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Editor(ledger, client).EditAsync(Input(), run.Token));
        Assert.Empty(ledger.Attempts);
    }

    [Fact]
    public async Task A_long_text_is_edited_in_pieces_that_say_so()
    {
        var champion = "## Eins\n\n" + new string('a', 300) + "\n\n## Zwei\n\n" + new string('b', 300);
        var options = new StylePassOptions { SplitAboveChars = 400 };
        var client = new ScriptedStyleClient((request, _) =>
            Answer(Envelope(request.UserPrompt.Contains("## Eins", StringComparison.Ordinal) ? "## Eins\n\nkurz" : "## Zwei\n\nknapp")));
        var gate = new FakeGate();

        var attempt = await Editor(Ledger(champion), client, gate: gate, options: options).EditAsync(Input(), default);

        Assert.Equal(StyleCallOutcome.Answered, attempt.Outcome);
        Assert.Equal(2, attempt.Calls);
        Assert.Equal(2, gate.Entries.Count);
        Assert.Equal("## Eins\n\nkurz" + StyleSplitter.PieceSeparator + "## Zwei\n\nknapp", attempt.Edited);
        Assert.Contains(StyleAuflagenKinds.Excerpt, attempt.AuflagenKinds);
        Assert.False(attempt.Constraints.Excerpt);
        Assert.Equal(0.04m, attempt.CostUsd);
    }

    [Fact]
    public async Task A_piece_that_no_longer_fits_stays_as_it_was()
    {
        var champion = "## Eins\n\n" + new string('a', 300) + "\n\n## Zwei\n\n" + new string('b', 300);
        var calls = 0;
        var budget = new FakeBudget { Left = () => Volatile.Read(ref calls) == 0 ? TimeSpan.FromMinutes(10) : TimeSpan.Zero };
        var client = new ScriptedStyleClient((request, _) =>
        {
            Interlocked.Increment(ref calls);
            return Answer(Envelope("kurz"));
        });
        var gate = new SemaphoreSlim(1);

        var attempt = await Editor(Ledger(champion), client, budget, new OneAtATime(gate),
            new StylePassOptions { SplitAboveChars = 400 }).EditAsync(Input(), default);

        Assert.Equal(StyleCallOutcome.Answered, attempt.Outcome);
        Assert.Equal(1, attempt.PiecesNotEdited);
        Assert.Single(client.Requests);
        Assert.Contains(attempt.EditedPieces, p => p == "kurz");
        Assert.Contains(attempt.EditedPieces, attempt.OriginalPieces.Contains);
    }

    private sealed class OneAtATime(SemaphoreSlim slot) : IModelCallGate
    {
        public async Task<IDisposable?> EnterAsync(string provider, TimeSpan maxWait, CancellationToken ct)
        {
            await slot.WaitAsync(ct);
            return new Release(slot);
        }

        private sealed class Release(SemaphoreSlim slot) : IDisposable
        {
            public void Dispose() => slot.Release();
        }
    }
}
