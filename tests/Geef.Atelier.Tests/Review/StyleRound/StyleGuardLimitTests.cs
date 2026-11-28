using Geef.Atelier.Core.Configuration;
using Geef.Atelier.Infrastructure.Pipeline.Review;
using Geef.Atelier.Infrastructure.Pipeline.Review.Style;
using Geef.Sdk.Results;
using Microsoft.Extensions.Logging.Abstractions;
using static Geef.Atelier.Tests.Review.StyleRound.StyleRoundDoubles;

namespace Geef.Atelier.Tests.Review.StyleRound;

/// <summary>The checks without a model of a style edit stop when their time is up or the run is cancelled.</summary>
public sealed class StyleGuardLimitTests
{
    private static async Task<FakeStyleLedger> AnsweredAsync()
    {
        var ledger = new FakeStyleLedger { ChampionText = "## A\n\nEins mit 40 Euro.\n\n## B\n\nZwei." };
        var client = new ScriptedStyleClient((_, _) => Answer(Envelope("## A\n\nEins.\n\n## B\n\nZwei.")));
        await Editor(ledger, client).EditAsync(Input(), default);
        return ledger;
    }

    [Fact]
    public async Task Checks_that_do_not_finish_in_time_record_nothing_so_that_the_edit_counts_as_unverified()
    {
        var ledger = await AnsweredAsync();
        var guard = new StyleGuardReviewer(new StylePassOptions(), ledger, NullLogger<StyleGuardReviewer>.Instance, TimeSpan.FromTicks(-1));

        var result = await guard.ReviewAsync(Context(3), default);

        Assert.Equal(ReviewDecision.Failed, result.Decision);
        Assert.Null(ledger.StyleRoundFor(3)!.Guard);
    }

    [Fact]
    public async Task The_cancellation_of_the_run_is_observed()
    {
        var ledger = await AnsweredAsync();
        var guard = new StyleGuardReviewer(new StylePassOptions(), ledger, NullLogger<StyleGuardReviewer>.Instance);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => guard.ReviewAsync(Context(3), new CancellationToken(canceled: true)));
    }
}
