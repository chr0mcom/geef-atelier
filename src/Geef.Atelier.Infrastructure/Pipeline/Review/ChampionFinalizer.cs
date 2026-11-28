using Geef.Atelier.Core.Domain;
using Geef.Atelier.Core.Domain.Warnings;
using Geef.Sdk.Context;
using Geef.Sdk.Providers;
using Geef.Sdk.Results;
using Microsoft.Extensions.Logging;

namespace Geef.Atelier.Infrastructure.Pipeline.Review;

/// <summary>
/// The finalizer of a run with review rounds. It delivers what the ledger decided (text, iteration and stop sentence), never what the
/// last iteration or the iteration the SDK picked holds. It makes no call, never throws and gives the same result every time it is
/// asked: when a first finalisation throws, the SDK calls it again without middleware and without a cancellation token.
/// </summary>
internal sealed class ChampionFinalizer(ReviewLedger ledger, ILogger<ChampionFinalizer> logger) : IFinalizer<FinalizedDocument>
{
    /// <inheritdoc/>
    public Task<FinalizeResult<FinalizedDocument>> FinalizeAsync(IRunContext context, CancellationToken cancellationToken)
    {
        var iterations = context.TryGet(GeefKeys.CurrentIteration, out var current) ? current : 0;
        var markdown = context.TryGet(AtelierContextKeys.CurrentDraft, out var draft) ? draft ?? string.Empty : string.Empty;
        int? delivered = null;
        string? stopMessage = null;
        try
        {
            iterations = Math.Max(iterations, ledger.Rounds.Count);
            if (ledger.Delivered is { } decided)
                (markdown, delivered) = (decided.Text, decided.Iteration);
            else if (ledger.Champion is { } champion)
                (markdown, delivered) = (champion.Text, champion.Iteration);
            stopMessage = ledger.StopMessage;
        }
        catch (Exception ex)
        {
            logger.LogError("Run {RunId}: the delivered text could not be read from the ledger: {Error}", ledger.RunId, ex.ToRedactedLogText());
        }

        return Task.FromResult(new FinalizeResult<FinalizedDocument>
        {
            Output = new FinalizedDocument
            {
                Markdown = markdown,
                IterationCount = iterations,
                DeliveredIteration = delivered,
                StopMessage = stopMessage,
            },
            FinalContext = context,
            Summary = delivered is { } number ? $"Delivered the version of iteration {number}." : "Delivered the last text.",
        });
    }
}
