using Geef.Atelier.Core.Configuration;
using Geef.Atelier.Core.Domain.Checks;
using Geef.Atelier.Core.Domain.Crew.Models;
using Geef.Atelier.Core.Domain.Review;
using Geef.Atelier.Core.Domain.Warnings;
using Geef.Atelier.Core.Domain.Writing;
using Geef.Atelier.Infrastructure.Llm;
using Geef.Atelier.Infrastructure.Pipeline.Direct;
using Geef.Atelier.Infrastructure.Pipeline.Review.Reviewers;
using Geef.Atelier.Infrastructure.Pipeline.Review.Style;
using Geef.Sdk.Context;
using Geef.Sdk.Events;
using Geef.Sdk.Providers;
using Geef.Sdk.Results;
using Microsoft.Extensions.Logging;

namespace Geef.Atelier.Infrastructure.Pipeline.Review;

/// <summary>
/// The execution step of a run with review rounds. What an iteration does comes from the ledger: the first draft (or, for a resumed
/// run and a run that only catches up the style edit, the earlier text taken over word for word without a writer call), a revision of
/// the best version by the editor's plan, a targeted repair of a version that made something worse, or the style edit of the best
/// version. It records the version and sets the draft, the writer's notes and the kind of the round in the context. From the second
/// iteration on it never throws (except for the cancellation of the run): a revision that fails keeps the text it started from.
/// </summary>
internal sealed class RoundExecutor(
    DirectWriterExecutor writer,
    IStyleEditor styleEditor,
    ReviewLedger ledger,
    ReviewOptions options,
    bool takesOverSeed,
    IRunWarningSink warnings,
    IGeefEventSink events,
    Guid runId,
    ILogger<RoundExecutor> logger) : IExecutionStep
{
    private static readonly LlmTokenUsage NoUsage = new() { InputTokens = 0, OutputTokens = 0 };

    /// <inheritdoc/>
    public async Task<ExecutionResult> RunAsync(IRunContext context, CancellationToken cancellationToken)
    {
        var iteration = context.GetRequired(GeefKeys.CurrentIteration);
        if (iteration == 1)
            return await FirstAsync(context, cancellationToken);

        try
        {
            return ledger.Next?.Next switch
            {
                NextStep.Revise => await ReviseRoundAsync(context, iteration, cancellationToken),
                NextStep.Repair => await RepairRoundAsync(context, iteration, cancellationToken),
                NextStep.StylePass or NextStep.StyleRetry when ledger.StyleUnavailable is null =>
                    await StyleRoundAsync(context, iteration, cancellationToken),
                _ => await WithoutRevisionAsync(context, iteration, cancellationToken),
            };
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError("Run {RunId}: iteration {Iteration} failed; the text it started from is kept: {Error}",
                runId, iteration, ex.ToRedactedLogText());
            return await KeepAsync(context, iteration, cancellationToken);
        }
    }

    private async Task<ExecutionResult> FirstAsync(IRunContext context, CancellationToken ct)
    {
        var change = context.TryGet(AtelierContextKeys.RevisionHint, out var hint) && !string.IsNullOrWhiteSpace(hint) ? hint : null;
        if (ledger.Rubric is null)
        {
            logger.LogWarning("Run {RunId}: the planning step did not run; the substitute standard is used.", runId);
            ledger.SetRubric(RubricRules.Fallback(change));
            await warnings.ReportAsync(runId, RunWarningSources.Advisor, RunWarningCodes.AdvisorPlanFailed, ReviewWarningMessages.PlanFailed, 1, ct);
        }

        var seed = context.TryGet(AtelierContextKeys.SeedDraft, out var s) && !string.IsNullOrWhiteSpace(s) ? s : null;
        if (seed is not null && (takesOverSeed || ledger.RestyleOnly))
        {
            var takenOver = TakenOverNotes(seed);
            ledger.BeginRound(1, RoundKind.Draft, seed);
            ledger.RecordVersion(1, seed, takenOver);
            return Result(context, seed, takenOver, NoUsage, RoundKind.Draft,
                ledger.RestyleOnly ? "took over the earlier text; only the style edit is caught up" : "took over the earlier text");
        }

        var written = await writer.RunAsync(context, ct);
        var text = written.UpdatedContext.GetRequired(AtelierContextKeys.CurrentDraft);
        var notes = written.UpdatedContext.TryGet(AtelierContextKeys.WriterNotes, out var n) ? n : null;
        ledger.BeginRound(1, RoundKind.Draft, seed);
        ledger.RecordVersion(1, text, notes);
        return written with { UpdatedContext = written.UpdatedContext.Set(AtelierContextKeys.RoundKind, RoundKind.Draft) };
    }

    private async Task<ExecutionResult> ReviseRoundAsync(IRunContext context, int iteration, CancellationToken ct)
    {
        var plan = ledger.PlanFor(iteration);
        if (plan is null)
        {
            logger.LogWarning("Run {RunId}: the editing step of iteration {Iteration} did not run; only the clear problems are passed on.",
                runId, iteration);
            var basis = ledger.WritingBase ?? throw new InvalidOperationException("A revision needs a version to start from.");
            plan = RevisionPlanRules.FromBlockingOnly(ledger.OpenFindings(basis.Iteration), Constraints(context).ForbidPlaceholders);
            ledger.RecordPlan(iteration, plan);
            await warnings.ReportAsync(runId, RunWarningSources.Advisor, RunWarningCodes.AdvisorEditFailed, ReviewWarningMessages.EditFailed,
                iteration, ct);
        }

        return plan.IsEmpty
            ? await WithoutRevisionAsync(context, iteration, ct)
            : await WriteVersionAsync(context, iteration, RoundKind.Revision, plan, ct);
    }

    private async Task<ExecutionResult> RepairRoundAsync(IRunContext context, int iteration, CancellationToken ct)
    {
        var plan = ledger.WritingBase?.Recheck is { } recheck
            ? RevisionPlanRules.ForRepair(recheck, Constraints(context).ForbidPlaceholders)
            : null;
        if (plan is null || plan.IsEmpty)
            return await WithoutRevisionAsync(context, iteration, ct);
        ledger.RecordPlan(iteration, plan);
        return await WriteVersionAsync(context, iteration, RoundKind.Repair, plan, ct);
    }

    private async Task<ExecutionResult> WriteVersionAsync(IRunContext context, int iteration, RoundKind kind, RevisionPlan plan,
        CancellationToken ct)
    {
        var basis = ledger.WritingBase ?? throw new InvalidOperationException("A revision needs a version to start from.");
        ledger.BeginRound(iteration, kind, basis.Text);

        var left = ledger.TimeLeft(ModelSlot.Executor);
        var limit = left < options.WriterRevisionTimeLimit ? left : options.WriterRevisionTimeLimit;
        var length = ReviewPromptText.LengthSentence(basis.Text, Constraints(context), ledger.Rubric?.Length);

        WriterPass? pass = null;
        try
        {
            pass = await writer.ReviseAsync(context, iteration, basis.Text, basis.Notes, plan, length, limit, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogWarning("Run {RunId}: the revision of iteration {Iteration} could not be written: {Error}",
                runId, iteration, ex.ToRedactedLogText());
        }

        if (pass is null || pass.Outcome == WriterPassOutcome.NoText)
        {
            await RevisionFailedAsync(iteration, ct);
            return Result(context, basis.Text, Carried(basis.Notes, basis.Text), pass?.Usage ?? NoUsage, kind, "the revision could not be written");
        }

        ledger.RecordVersion(iteration, pass.Split.Text, pass.Split);
        ledger.MarkSentToWriter([.. plan.Changes.SelectMany(c => c.Because).Distinct(StringComparer.Ordinal)]);
        return Result(context, pass.Split.Text, pass.Split, pass.Usage, kind,
            $"{kind} changes={plan.Changes.Count} outcome={pass.Outcome} tokens_in={pass.Usage.InputTokens} tokens_out={pass.Usage.OutputTokens}");
    }

    private async Task<ExecutionResult> WithoutRevisionAsync(IRunContext context, int iteration, CancellationToken ct)
    {
        ledger.EndRevisions(ReviewStopReason.Clean);
        if (ledger.StyleUnavailable is null)
            return await StyleRoundAsync(context, iteration, ct);

        var champion = ledger.Champion ?? throw new InvalidOperationException("There is no version to keep.");
        ledger.BeginRound(iteration, RoundKind.Revision, champion.Text);
        ledger.MarkWithoutRevision(iteration);
        return Result(context, champion.Text, Carried(champion.Notes, champion.Text), NoUsage, RoundKind.Revision, "nothing to revise");
    }

    private async Task<ExecutionResult> StyleRoundAsync(IRunContext context, int iteration, CancellationToken ct)
    {
        var champion = ledger.Champion ?? throw new InvalidOperationException("The style edit needs a checked version.");
        var attempt = ledger.StyleRounds.Count + 1;
        ledger.BeginRound(iteration, RoundKind.StylePass, champion.Text);
        ledger.StartStylePhase();
        await PublishAsync(new StyleRoundStartedEvent(runId.ToString(), iteration, attempt, DateTimeOffset.UtcNow), ct);

        var predecessor = ledger.Predecessor;
        var changed = context.TryGet(AtelierContextKeys.RevisionHint, out var hint) && !string.IsNullOrWhiteSpace(hint);
        var revision = changed || predecessor is { RestyleOnly: true, Revision: true };
        var given = context.TryGet(AtelierContextKeys.SeedDraft, out var s) && !string.IsNullOrWhiteSpace(s) ? s : null;
        var seed = predecessor is { RestyleOnly: true }
            ? predecessor.ChangedText
            : changed || TakesOverEditedText(predecessor, given) ? given : null;

        try
        {
            await styleEditor.EditAsync(new StyleEditInput(iteration, attempt, Constraints(context), revision, seed), ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError("Run {RunId}: the style edit of iteration {Iteration} failed: {Error}", runId, iteration, ex.ToRedactedLogText());
        }

        if (ledger.StyleRoundFor(iteration) is null)
            RecordFailedStyleAttempt(iteration, attempt, champion.Text);
        var made = ledger.StyleRoundFor(iteration)!.Attempt;
        var text = made.Edited ?? made.Original;
        return Result(context, text, Carried(champion.Notes, text), NoUsage, RoundKind.StylePass,
            $"style attempt={attempt} outcome={made.Outcome} calls={made.Calls}");
    }

    private bool TakesOverEditedText(ReviewPredecessor? predecessor, string? given) =>
        takesOverSeed && predecessor is { StyleDelivered: true, Text: { } edited } && string.Equals(edited, given, StringComparison.Ordinal);

    private async Task<ExecutionResult> KeepAsync(IRunContext context, int iteration, CancellationToken ct)
    {
        var champion = ledger.Champion;
        var style = ledger.Next?.Next is NextStep.StylePass or NextStep.StyleRetry;
        if (ledger.RoundFor(iteration) is not { } round)
        {
            ledger.BeginRound(iteration, style ? RoundKind.StylePass : RoundKind.Revision, champion?.Text);
            round = ledger.RoundFor(iteration)!;
        }

        if (round.Kind == RoundKind.StylePass)
        {
            if (ledger.StyleRoundFor(iteration) is null)
                RecordFailedStyleAttempt(iteration, ledger.StyleRounds.Count + 1, champion?.Text ?? string.Empty);
        }
        else if (round.Version == 0 || round.Text == round.BaseText || round.Text.Length == 0)
        {
            await RevisionFailedAsync(iteration, ct);
        }

        var text = ledger.RoundFor(iteration)!.Text;
        return Result(context, text, Carried(champion?.Notes, text), NoUsage, round.Kind, "kept the earlier text after an error");
    }

    private void RecordFailedStyleAttempt(int iteration, int attempt, string original) =>
        ledger.RecordStyleAttempt(new StyleAttempt(iteration, attempt, StyleCallOutcome.ServiceFailed, original, [original], [], null, 0,
            new Core.Domain.Review.Style.StyleConstraints(null, 0, [], [], false, false, false, [], false, []), [], null,
            ModelMatrix.StyleEditorModel, null, null, 0));

    private async Task RevisionFailedAsync(int iteration, CancellationToken ct)
    {
        ledger.RecordRevisionFailed(iteration);
        await warnings.ReportAsync(runId, RunWarningSources.Review, RunWarningCodes.RevisionFailed, ReviewWarningMessages.RevisionFailed,
            iteration, ct);
    }

    private WriterNotesSplit TakenOverNotes(string seed)
    {
        var predecessor = ledger.Predecessor;
        return predecessor?.Report is { NotesStatus: WriterNotesStatus.Ok or WriterNotesStatus.CarriedOver, WriterNotes: { } notes }
               && (predecessor.Text is null || string.Equals(predecessor.Text, seed, StringComparison.Ordinal))
            ? new WriterNotesSplit(seed, notes, WriterNotesStatus.CarriedOver)
            : new WriterNotesSplit(seed, WriterNotes.Empty, WriterNotesStatus.Off);
    }

    private static WriterNotesSplit Carried(WriterNotesSplit? notes, string text) =>
        notes is null
            ? new WriterNotesSplit(text, WriterNotes.Empty, WriterNotesStatus.Off)
            : notes with { Text = text, Status = notes.Status == WriterNotesStatus.Ok ? WriterNotesStatus.CarriedOver : notes.Status };

    private static OrderConstraints Constraints(IRunContext context) =>
        context.TryGet(AtelierContextKeys.OrderConstraints, out var c) && c is not null ? c : OrderConstraints.None;

    private static ExecutionResult Result(IRunContext context, string text, WriterNotesSplit notes, LlmTokenUsage usage, RoundKind kind, string note) => new()
    {
        UpdatedContext = context
            .Set(AtelierContextKeys.CurrentDraft, text)
            .Set(AtelierContextKeys.WriterNotes, notes)
            .Set(AtelierContextKeys.TokenUsage, usage)
            .Set(AtelierContextKeys.RoundKind, kind),
        Notes = [note],
    };

    private async Task PublishAsync(IGeefEvent geefEvent, CancellationToken ct)
    {
        try
        {
            await events.PublishAsync(geefEvent, ct);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogError("Run {RunId}: the start of a round could not be published: {Error}", runId, ex.ToRedactedLogText());
        }
    }
}
