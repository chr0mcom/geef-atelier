using Geef.Atelier.Core.Configuration;
using Geef.Atelier.Core.Domain.Review;
using Geef.Atelier.Infrastructure.Pipeline;
using Geef.Atelier.Infrastructure.Pipeline.Review;
using Geef.Sdk.Context;
using Geef.Sdk.Policies;
using Geef.Sdk.Results;
using Geef.Sdk.Runtime;
using Microsoft.Extensions.Logging.Abstractions;

namespace Geef.Atelier.Tests.Review.Pipeline;

public sealed class PolicyAndFinalizerTests
{
    private static ReviewLedger OneVersion()
    {
        var ledger = new ReviewLedger(Guid.NewGuid(), new ReviewOptions(), new StylePassOptions(), TimeProvider.System);
        ledger.BeginRound(1, RoundKind.Draft, null);
        ledger.RecordVersion(1, "Die geprüfte Fassung.", null);
        ledger.CloseCheckRound(1, null);
        return ledger;
    }

    private static ReviewRoundsPolicy Policy(ReviewLedger ledger, ReviewOptions? review = null) =>
        new(ledger, review ?? new ReviewOptions(), new StylePassOptions(), new DirectOptions(), NullLogger<ReviewRoundsPolicy>.Instance);

    private static EvaluationAggregate Empty => new() { Reviews = [] };

    [Fact]
    public void A_policy_that_fails_ends_the_run_with_the_best_version_instead_of_throwing()
    {
        var ledger = OneVersion();

        var decision = Policy(ledger, null!).Evaluate(null!, Empty, TimeSpan.Zero);

        Assert.Equal(ConvergenceDecision.StopTimeBudgetReached, decision);
        Assert.Equal(("Die geprüfte Fassung.", 1), (ledger.Delivered!.Text, ledger.Delivered.Iteration));
        Assert.Equal(ReviewRoundsPolicy.LimitMessage, ledger.StopMessage);
    }

    [Fact]
    public void Asked_twice_the_policy_gives_the_same_answer()
    {
        var ledger = OneVersion();
        var policy = Policy(ledger);
        var history = new IterationHistory();

        var first = policy.Evaluate(history, Empty, TimeSpan.Zero);
        var next = ledger.Next;
        var second = policy.Evaluate(history, Empty, TimeSpan.Zero);

        Assert.Equal((first, next), (second, ledger.Next));
    }

    [Fact]
    public async Task The_finalizer_delivers_the_ledger_and_asked_twice_gives_the_same_even_after_a_cancellation()
    {
        var ledger = OneVersion();
        ledger.SetDelivered(new DeliveredText("Der Lieferstand.", 3, StylePassState.Applied, null));
        ledger.SetStopMessage("Offen.");
        var finalizer = new ChampionFinalizer(ledger, NullLogger<ChampionFinalizer>.Instance);
        var context = new RunContext().Set(AtelierContextKeys.CurrentDraft, "Der letzte Text.").Set(GeefKeys.CurrentIteration, 4);
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();

        var first = await finalizer.FinalizeAsync(context, CancellationToken.None);
        var second = await finalizer.FinalizeAsync(context, cancelled.Token);

        Assert.Equal(first.Output, second.Output);
        Assert.Equal(("Der Lieferstand.", (int?)3, "Offen.", 4),
            (first.Output.Markdown, first.Output.DeliveredIteration, first.Output.StopMessage, first.Output.IterationCount));
        Assert.Same(context, first.FinalContext);
    }

    [Fact]
    public async Task Without_a_delivery_the_finalizer_gives_the_best_version_never_the_last_draft()
    {
        var finalizer = new ChampionFinalizer(OneVersion(), NullLogger<ChampionFinalizer>.Instance);
        var context = new RunContext().Set(AtelierContextKeys.CurrentDraft, "Eine abgelehnte Fassung.");

        var result = await finalizer.FinalizeAsync(context, CancellationToken.None);

        Assert.Equal(("Die geprüfte Fassung.", (int?)1), (result.Output.Markdown, result.Output.DeliveredIteration));
    }
}
