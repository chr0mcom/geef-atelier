using System.Text.Json;
using System.Text.Json.Serialization;
using Geef.Atelier.Core.Domain;
using Geef.Atelier.Core.Domain.FactCheck;
using Geef.Atelier.Core.Domain.Review;
using Geef.Atelier.Core.Notifications;
using Geef.Atelier.Infrastructure.Pipeline;
using Geef.Atelier.Infrastructure.Pipeline.Review;
using Geef.Sdk.Context;
using Geef.Sdk.Events;
using Geef.Sdk.Policies;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Geef.Atelier.Infrastructure.Persistence;

/// <summary>
/// Stores the events of one pipeline run: the raw journal, iterations, findings and the end of the run. The final text it writes is
/// the one of the last execution; for a run with review rounds (its iterations carry <see cref="AtelierContextKeys.RoundKind"/>)
/// the delivered text need not be that of any particular iteration, so the sink leaves it to the caller of the pipeline.
/// </summary>
internal sealed class PostgresEventSink(
    Guid                 atelierRunId,
    IServiceScopeFactory scopeFactory,
    IRunNotifier         notifier,
    ILogger              logger) : IGeefEventSink
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        ReferenceHandler = ReferenceHandler.IgnoreCycles,
        WriteIndented    = false
    };

    private const int FindingColumnChars = 60;
    private const int CriterionColumnChars = 40;
    private const int DispositionColumnChars = 20;
    private const int DecisionColumnChars = 30;

    private volatile IRunContext? _lastExecutionContext;

    public async ValueTask PublishAsync(IGeefEvent geefEvent, CancellationToken cancellationToken)
    {
        try
        {
            await HandleEventAsync(geefEvent, cancellationToken);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "PostgresEventSink failed for event {EventType} on run {RunId}",
                geefEvent.GetType().Name, atelierRunId);
        }
    }

    private async Task HandleEventAsync(IGeefEvent geefEvent, CancellationToken ct)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AtelierDbContext>();

        try
        {
            await PersistRawEventAsync(db, geefEvent, ct);
        }
        catch (Exception ex)
        {
            // The audit journal must never suppress run-state handling; clear the tracker so the
            // poisoned EventEntity cannot resurface in a later SaveChanges of this handler.
            db.ChangeTracker.Clear();
            logger.LogWarning(ex, "Raw event persistence failed for {EventType} on run {RunId}; continuing with state handling.",
                geefEvent.GetType().Name, atelierRunId);
        }

        switch (geefEvent)
        {

            case PipelineStartedEvent started:
                await db.Runs
                    .Where(r => r.Id == atelierRunId)
                    .ExecuteUpdateAsync(s => s
                        .SetProperty(r => r.StartedAt, r => r.StartedAt ?? started.Timestamp), ct);
                break;

            case ExecutionCompletedEvent exec:
                _lastExecutionContext = exec.Result.UpdatedContext;

                var draft = exec.Result.UpdatedContext.TryGet(AtelierContextKeys.CurrentDraft, out var d) ? (d ?? string.Empty) : string.Empty;
                await db.Iterations.AddAsync(new IterationEntity
                {
                    Id              = Guid.NewGuid(),
                    RunId           = atelierRunId,
                    IterationNumber = exec.Iteration,
                    ArtifactText    = draft,
                    CreatedAt       = exec.Timestamp,
                    Kind            = exec.Result.UpdatedContext.TryGet(AtelierContextKeys.RoundKind, out var kind) ? kind.ToString() : null
                }, ct);
                await db.SaveChangesAsync(ct);

                if (exec.Result.UpdatedContext.TryGet(AtelierContextKeys.TokenUsage, out var usage) && usage is not null)
                {
                    var delta = usage.InputTokens + usage.OutputTokens;
                    await db.Runs
                        .Where(r => r.Id == atelierRunId)
                        .ExecuteUpdateAsync(s => s
                            .SetProperty(r => r.TokensTotal, r => r.TokensTotal + delta), ct);
                }
                break;

            case EvaluationApprovedEvent approved:
                await PersistFindingsAsync(db, approved.Aggregate.AllFindings, approved.Iteration, ct);
                break;

            case EvaluationRejectedEvent rejected:
                await PersistFindingsAsync(db, rejected.Aggregate.AllFindings, rejected.Iteration, ct);
                break;

            case RoundDecidedEvent decided:
                var decision = Bounded(decided.Decision, DecisionColumnChars);
                await db.Iterations
                    .Where(i => i.RunId == atelierRunId && i.IterationNumber == decided.Iteration)
                    .ExecuteUpdateAsync(s => s.SetProperty(i => i.Decision, decision), ct);
                break;

            case PipelineCompletedEvent completed:
                var reviewed = _lastExecutionContext?.TryGet(AtelierContextKeys.RoundKind, out _) == true;
                var finalText = _lastExecutionContext?.TryGet(AtelierContextKeys.CurrentDraft, out var ft) == true ? ft : null;
                if (completed.Success && reviewed)
                {
                    await db.Runs
                        .Where(r => r.Id == atelierRunId)
                        .ExecuteUpdateAsync(s => s
                            .SetProperty(r => r.Status,      RunStatus.Completed)
                            .SetProperty(r => r.CompletedAt, geefEvent.Timestamp), ct);
                }
                else if (completed.Success)
                {
                    await db.Runs
                        .Where(r => r.Id == atelierRunId)
                        .ExecuteUpdateAsync(s => s
                            .SetProperty(r => r.Status,      RunStatus.Completed)
                            .SetProperty(r => r.CompletedAt, geefEvent.Timestamp)
                            .SetProperty(r => r.FinalText,   finalText)
                            .SetProperty(r => r.WordCount,   WordCounter.Count(finalText)), ct);
                }
                else
                {
                    // Terminal-state fallback FIRST: PublishAsync swallows per-event persistence
                    // errors, so a transiently lost PipelineFailedEvent write would otherwise
                    // strand the run in Running until the next service restart. Guarded on
                    // Running, this is idempotent and never overwrites an already persisted
                    // Failed/Aborted status; running it before the draft update ensures a later
                    // draft-write failure cannot suppress the terminal transition.
                    await db.Runs
                        .Where(r => r.Id == atelierRunId && r.Status == RunStatus.Running)
                        .ExecuteUpdateAsync(s => s
                            .SetProperty(r => r.Status,       RunStatus.Failed)
                            .SetProperty(r => r.CompletedAt,  geefEvent.Timestamp)
                            .SetProperty(r => r.ErrorMessage, RunStopMessageExtensions.StoppedWithOpenPointsMessage), ct);

                    if (reviewed)
                        break;

                    // Best-effort completion after non-convergence: the PipelineFailedEvent
                    // handler (or the fallback above) owns Status/CompletedAt/ErrorMessage —
                    // only surface the best-effort draft, never touch the failure status.
                    await db.Runs
                        .Where(r => r.Id == atelierRunId)
                        .ExecuteUpdateAsync(s => s
                            .SetProperty(r => r.FinalText, finalText)
                            .SetProperty(r => r.WordCount, WordCounter.Count(finalText)), ct);
                }
                break;

            case PipelineFailedEvent failed:
                var isAbort    = failed.Reason == ConvergenceDecision.AbortCriticalBlocker;
                var failStatus = isAbort ? RunStatus.Aborted : RunStatus.Failed;
                var errorMsg   = failed.Reason.ToRunStopMessage();
                logger.LogInformation("Run {RunId} stopped before all checks passed (reason: {Reason}).", atelierRunId, failed.Reason);
                await db.Runs
                    .Where(r => r.Id == atelierRunId)
                    .ExecuteUpdateAsync(s => s
                        .SetProperty(r => r.Status,       failStatus)
                        .SetProperty(r => r.CompletedAt,  geefEvent.Timestamp)
                        .SetProperty(r => r.ErrorMessage, errorMsg), ct);

                await PersistMissingFindingsAsync(db, failed.History, ct);
                break;
        }

        try
        {
            await notifier.NotifyRunUpdatedAsync(atelierRunId, ct);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "IRunNotifier failed for run {RunId}; UI update skipped", atelierRunId);
        }
    }

    private async Task PersistFindingsAsync(
        AtelierDbContext          db,
        IReadOnlyList<Geef.Sdk.Results.Finding> findings,
        int                       iterationNumber,
        CancellationToken         ct)
    {
        var iteration = await db.Iterations
            .Where(i => i.RunId == atelierRunId && i.IterationNumber == iterationNumber)
            .FirstOrDefaultAsync(ct);

        if (iteration is null) return;

        foreach (var finding in findings)
        {
            await db.Findings.AddAsync(new FindingEntity
            {
                Id           = Guid.NewGuid(),
                IterationId  = iteration.Id,
                ReviewerName = finding.ReviewerName,
                Severity     = finding.Severity.ToAtelierSeverity(),
                Message      = finding.Message,
                CreatedAt    = DateTimeOffset.UtcNow,
                Category     = Bounded(finding.Category, FindingColumnChars),
                Code         = Bounded(MetadataText(finding, FactFindingMetadata.Code), FindingColumnChars),
                Quote        = MetadataText(finding, FactFindingMetadata.Quote),
                CriterionId  = Bounded(MetadataText(finding, ReviewFindingMetadata.Criterion), CriterionColumnChars),
                Disposition  = Bounded(MetadataText(finding, ReviewFindingMetadata.Disposition), DispositionColumnChars),
            }, ct);
        }
        await db.SaveChangesAsync(ct);
    }


    private static string? MetadataText(Geef.Sdk.Results.Finding finding, string key) =>
        finding.Metadata is not null && finding.Metadata.TryGetValue(key, out var value) && value?.ToString() is { Length: > 0 } text
            ? text
            : null;

    private static string? Bounded(string? value, int max) =>
        value is null ? null : value.Length <= max ? value : value[..max];

    /// <summary>
    /// The SDK publishes no evaluation event for the iteration that ends a non-converged run (stop on max
    /// iterations, time budget or critical blocker) nor for the iteration that triggers a convergence-failure
    /// recovery pass, so their findings only live in the history. Persists them for every iteration that has
    /// findings in the history but none in the database; iterations already persisted through an evaluation event
    /// are left untouched, so nothing is counted twice.
    /// </summary>
    private async Task PersistMissingFindingsAsync(AtelierDbContext db, Geef.Sdk.Runtime.IterationHistory history, CancellationToken ct)
    {
        foreach (var record in history.Records)
        {
            var findings = record.EvaluationResult.AllFindings;
            if (findings.Count == 0)
                continue;

            var alreadyPersisted = await db.Findings
                .AnyAsync(f => db.Iterations.Any(i => i.Id == f.IterationId
                                                     && i.RunId == atelierRunId
                                                     && i.IterationNumber == record.Iteration), ct);
            if (!alreadyPersisted)
                await PersistFindingsAsync(db, findings, record.Iteration, ct);
        }
    }

    private async Task PersistRawEventAsync(AtelierDbContext db, IGeefEvent geefEvent, CancellationToken ct)
    {
        string payload;
        try
        {
            payload = JsonSerializer.Serialize(geefEvent, geefEvent.GetType(), SerializerOptions);
        }
        catch (Exception ex)
        {
            payload = JsonSerializer.Serialize(new { type = geefEvent.GetType().Name, error = ex.Message });
        }

        await db.Events.AddAsync(new EventEntity
        {
            Id          = 0,
            RunId       = atelierRunId,
            EventType   = geefEvent.GetType().Name,
            PayloadJson = payload,
            CreatedAt   = geefEvent.Timestamp
        }, ct);
        await db.SaveChangesAsync(ct);
    }
}
