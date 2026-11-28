using System.Globalization;
using System.Text.Json;
using Geef.Atelier.Application.Crew;
using Geef.Atelier.Application.Orders;
using Geef.Atelier.Core.Configuration;
using Geef.Atelier.Core.Domain;
using Geef.Atelier.Core.Domain.Crew;
using Geef.Atelier.Core.Domain.Warnings;
using Geef.Atelier.Core.Persistence;
using Geef.Atelier.Core.Domain.Orders;
using Geef.Atelier.Core.Persistence.Orders;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Geef.Atelier.Application.Runs;

internal sealed class RunService(
    IRunRepository                        repository,
    ILogger<RunService>                   logger,
    IRunWarningRepository                 warningRepository,
    IOrderRepository                      orderRepository,
    IOptions<OrderOptions>?               orderOptions = null,
    IFinalEditAvailability?               finalEdit = null) : IRunService
{
    private static readonly JsonSerializerOptions SnapshotJsonOpts =
        new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    /// <inheritdoc/>
    public async Task<RunEntity?> GetRunAsync(Guid runId, string? requestingUsername, CancellationToken cancellationToken = default)
    {
        var run = await repository.GetByIdAsync(runId, cancellationToken);
        if (run is null) return null;
        if (requestingUsername is not null && run.CreatedByUser != requestingUsername) return null;
        return run;
    }

    /// <inheritdoc/>
    public Task<IReadOnlyList<RunEntity>> ListRunsAsync(int limit = 20, RunStatus? statusFilter = null, string? requestingUsername = null, CancellationToken cancellationToken = default)
    {
        if (limit <= 0) throw new ArgumentOutOfRangeException(nameof(limit), "Limit must be positive.");
        return repository.ListAsync(limit, statusFilter, requestingUsername, cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<bool> CancelRunAsync(Guid runId, string? requestingUsername, CancellationToken cancellationToken = default)
    {
        if (requestingUsername is not null)
        {
            var run = await repository.GetByIdAsync(runId, cancellationToken);
            if (run is null || run.CreatedByUser != requestingUsername) return false;
        }
        return await repository.RequestCancellationAsync(runId, cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<RunDetails?> GetRunDetailsAsync(Guid runId, string? requestingUsername, CancellationToken cancellationToken = default)
    {
        var details = await repository.GetDetailsAsync(runId, cancellationToken);
        if (details is null) return null;
        if (requestingUsername is not null && details.Run.CreatedByUser != requestingUsername) return null;
        return details;
    }

    /// <inheritdoc/>
    public async Task<Guid> ResumeRunAsync(ResumeOptions options, string? requestingUsername, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);

        var details = await repository.GetDetailsAsync(options.ParentRunId, cancellationToken);
        if (details is null)
            throw new InvalidOperationException($"Run {options.ParentRunId} not found.");

        if (requestingUsername is not null && details.Run.CreatedByUser != requestingUsername)
            throw new InvalidOperationException(
                $"Run {options.ParentRunId} does not belong to user {requestingUsername}.");

        var styleCatchUp = options.UseSeedDraft && details.Run.MissesOnlyTheStyleEdit();
        if (!styleCatchUp && details.Run.Status is not (RunStatus.Aborted or RunStatus.Failed))
            throw new InvalidOperationException(
                $"Run {options.ParentRunId} is in status {details.Run.Status} and cannot be resumed. Only Aborted and Failed runs are resumable, and a run that only misses its final style edit, from its text.");

        if (styleCatchUp && finalEdit is not null && !await finalEdit.CanRunAsync(cancellationToken))
            throw new RunNotResumableException(RevisionLines.FinalEditUnavailable);

        if (details.Run.ResumeRefusal() is { } refusal)
            throw new RunNotResumableException(refusal);

        if (!CrewSnapshot.IsUsableForRun(details.Run.CrewSnapshot))
            throw new RunNotResumableException(RunNotResumableException.NotPreparedMessage);

        var seedDraftText = options.UseSeedDraft ? details.SeedText() : null;

        var snapshotJson = details.Run.CrewSnapshot;
        if (options.MaxIterationsOverride.HasValue && !string.IsNullOrEmpty(snapshotJson))
        {
            var snapshot = CrewSnapshot.Deserialize(snapshotJson);
            if (snapshot is not null)
            {
                var patched = snapshot with
                {
                    ConvergenceOverride = (snapshot.ConvergenceOverride ?? new ConvergencePolicyOverride(null, null, null, null))
                        with { MaxIterations = options.MaxIterationsOverride }
                };
                snapshotJson = JsonSerializer.Serialize(patched, SnapshotJsonOpts);
            }
        }

        if (details.Run.OrderId is not { } orderId)
            throw new RunNotResumableException(RunNotResumableException.NotPreparedMessage);

        if (styleCatchUp)
            return await CatchUpStyleEditAsync(details.Run, orderId, snapshotJson, cancellationToken);

        if (details.Run.ChangesAnEarlierVersion())
            return await ResumeChangeAsync(details.Run, orderId, snapshotJson, cancellationToken);

        var resumed = new RunEntity
        {
            Id = Guid.NewGuid(),
            CreatedAt = DateTimeOffset.UtcNow,
            Status = RunStatus.Pending,
            BriefingText = details.Run.BriefingText,
            CreatedByUser = details.Run.CreatedByUser,
            CrewTemplateName = details.Run.CrewTemplateName,
            CrewSnapshot = snapshotJson,
            TokensTotal = 0,
            OrderId = orderId,
            ParentRunId = options.ParentRunId,
            SeedDraftText = seedDraftText,
        };
        await orderRepository.AddRunAsync(orderId, resumed, cancellationToken);
        return resumed.Id;
    }

    private async Task<Guid> ResumeChangeAsync(RunEntity failed, Guid orderId, string? snapshotJson, CancellationToken cancellationToken)
    {
        var orderRuns = await orderRepository.ListRunsAsync(orderId, cancellationToken);
        var shown = OrderStateResolver.SelectShownRun(orderRuns)
                    ?? throw new RunNotResumableException(RevisionLines.NothingToChange);
        if ((shown.OrderVersion ?? 0) > (failed.OrderVersion ?? 0))
            throw new RunNotResumableException(RevisionLines.ResumeLaterVersion);
        var version = orderRuns.Max(r => r.OrderVersion ?? 0) + 1;
        var change = failed.RevisionHint!;
        var run = new RunEntity
        {
            Id = Guid.NewGuid(),
            CreatedAt = DateTimeOffset.UtcNow,
            Status = RunStatus.Pending,
            BriefingText = RevisionBrief.Compose(shown.BriefingText ?? string.Empty, change, version),
            CreatedByUser = failed.CreatedByUser,
            CrewTemplateName = failed.CrewTemplateName,
            CrewSnapshot = snapshotJson,
            TokensTotal = 0,
            OrderId = orderId,
            OrderVersion = version,
            ParentRunId = shown.Id,
            SeedDraftText = shown.FinalText,
            RevisionHint = change,
        };

        var (result, created, maxVersions) = await AddBasedOnShownAsync(orderId, shown.Id, run, cancellationToken);
        logger.LogInformation("Run {RunId} resumed as version {Version}, a change of version {BaseVersion} of order {OrderId}: {Result}.",
            failed.Id, created, shown.OrderVersion, orderId, result);
        return Started(result, run, maxVersions);
    }

    /// <summary>
    /// A new version that takes over the text of <paramref name="parent"/> word for word and only does the final style edit: no change is
    /// asked for, so the pipeline runs no review of its own (<see cref="ResumeRules.CatchesUpStyleEditOnly"/>). Refused when a later
    /// version of the order has a text, because the new version would replace it.
    /// </summary>
    private async Task<Guid> CatchUpStyleEditAsync(RunEntity parent, Guid orderId, string? snapshotJson, CancellationToken cancellationToken)
    {
        var orderRuns = await orderRepository.ListRunsAsync(orderId, cancellationToken);
        if (OrderStateResolver.SelectShownRun(orderRuns)?.Id != parent.Id)
            throw new RunNotResumableException(RevisionLines.StyleCatchUpLaterVersion);
        var run = new RunEntity
        {
            Id = Guid.NewGuid(),
            CreatedAt = DateTimeOffset.UtcNow,
            Status = RunStatus.Pending,
            BriefingText = parent.BriefingText,
            CreatedByUser = parent.CreatedByUser,
            CrewTemplateName = parent.CrewTemplateName,
            CrewSnapshot = snapshotJson,
            TokensTotal = 0,
            OrderId = orderId,
            OrderVersion = orderRuns.Max(r => r.OrderVersion ?? 0) + 1,
            ParentRunId = parent.Id,
            SeedDraftText = parent.FinalText,
        };

        var (result, created, maxVersions) = await AddBasedOnShownAsync(orderId, parent.Id, run, cancellationToken);
        logger.LogInformation("Run {RunId} resumed as version {Version} of order {OrderId} to catch up its final style edit: {Result}.",
            parent.Id, created, orderId, result);
        return Started(result, run, maxVersions);
    }

    private async Task<(RevisionStart Result, int? Version, int MaxVersions)> AddBasedOnShownAsync(
        Guid orderId, Guid baseRunId, RunEntity run, CancellationToken cancellationToken)
    {
        var maxVersions = (orderOptions?.Value ?? new OrderOptions()).MaxVersionsPerOrder;
        var (result, created) = await orderRepository.TryAddRevisionRunAsync(orderId, baseRunId, run, maxVersions, cancellationToken);
        return (result, created, maxVersions);
    }

    private static Guid Started(RevisionStart result, RunEntity run, int maxVersions) =>
        result switch
        {
            RevisionStart.Created => run.Id,
            RevisionStart.Busy or RevisionStart.BaseNotShown => throw new RunNotResumableException(RevisionLines.Busy),
            RevisionStart.TooManyVersions => throw new RunNotResumableException(
                string.Format(CultureInfo.InvariantCulture, RevisionLines.TooManyVersionsFormat, maxVersions)),
            RevisionStart.Cancelled => throw new RunNotResumableException(RevisionLines.Stopped),
            _ => throw new RunNotResumableException(RevisionLines.NotFound),
        };

    /// <inheritdoc/>
    public async Task<RunViewModel?> GetRunViewAsync(Guid runId, string? requestingUsername, CancellationToken cancellationToken = default)
    {
        var details = await repository.GetDetailsAsync(runId, cancellationToken);
        if (details is null)
            return null;
        if (requestingUsername is not null && details.Run.CreatedByUser != requestingUsername)
            return null;

        return new RunViewModel(
            details,
            CrewSnapshot.Deserialize(details.Run.CrewSnapshot),
            await warningRepository.ListByRunAsync(runId, cancellationToken));
    }

    /// <inheritdoc/>
    public async Task<bool> DeleteRunAsync(Guid runId, string? requestingUsername, CancellationToken cancellationToken = default)
    {
        var run = await GetRunAsync(runId, requestingUsername, cancellationToken);
        if (run is null) return false;

        if (run.Status is RunStatus.Pending or RunStatus.Running)
            throw new InvalidOperationException("Running or pending runs cannot be deleted. Cancel the run first.");

        var link = await orderRepository.GetLinkForRunAsync(runId, cancellationToken);
        await repository.DeleteAsync(runId, cancellationToken);

        if (link is { OrderId: var orderId } && (await orderRepository.ListRunsAsync(orderId, cancellationToken)).Count == 0)
            await orderRepository.DeleteAsync(orderId, cancellationToken);
        return true;
    }
}
