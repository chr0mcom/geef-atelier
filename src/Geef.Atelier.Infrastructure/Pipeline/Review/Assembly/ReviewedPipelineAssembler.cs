using System.Runtime.CompilerServices;
using Geef.Atelier.Core.Configuration;
using Geef.Atelier.Core.Domain;
using Geef.Atelier.Core.Domain.Checks;
using Geef.Atelier.Core.Domain.Crew;
using Geef.Atelier.Core.Domain.Crew.Models;
using Geef.Atelier.Core.Domain.Crew.Profiles;
using Geef.Atelier.Core.Domain.FactCheck;
using Geef.Atelier.Core.Domain.Reports;
using Geef.Atelier.Core.Domain.Review;
using Geef.Atelier.Core.Domain.Review.Style;
using Geef.Atelier.Core.Domain.Sources;
using Geef.Atelier.Core.Domain.Warnings;
using Geef.Atelier.Core.Domain.Writing;
using Geef.Atelier.Core.Persistence;
using Geef.Atelier.Core.Persistence.Sources;
using Geef.Atelier.Infrastructure.Pipeline.Assembly;
using Geef.Atelier.Infrastructure.Pipeline.Direct;
using Geef.Atelier.Infrastructure.Pipeline.Direct.FactCheck;
using Geef.Atelier.Infrastructure.Pipeline.Review.Advisors;
using Geef.Atelier.Infrastructure.Pipeline.Review.Reviewers;
using Geef.Atelier.Infrastructure.Pipeline.Review.Style;
using Geef.Sdk;
using Geef.Sdk.Policies;
using Geef.Sdk.Providers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Geef.Atelier.Infrastructure.Pipeline.Review.Assembly;

/// <summary>
/// The path with review rounds (template <see cref="SystemCrew.ReviewedTemplateName"/>): a strategy advisor before the first draft, the
/// writer, check rounds with every reviewer, an iteration advisor before each revision, acceptance by evidence, and the style edit of
/// the whole text with its checks and the comparison; the finalizer delivers what the ledger decided. A saved setup without every
/// check and role is refused, so that no round is ever left out silently. After the run it reports what the person has to know about
/// the checks and the style edit and stores the report.
/// </summary>
internal sealed class ReviewedPipelineAssembler(
    IOptions<SourceOptions> sourceOptions,
    IOptions<DirectOptions> directOptions,
    IOptions<ReviewOptions> reviewOptions,
    IOptions<StylePassOptions> styleOptions,
    IModelCallGate gate,
    IStylePassAvailability availability,
    TimeProvider? time = null) : IPipelineAssembler
{
    /// <summary>Message of a saved setup that lacks a check or a role of the review rounds.</summary>
    public const string IncompleteSetupMessage =
        "The saved setup of this task lacks a check or a step of the review rounds, so it cannot run. Please start it again.";

    private static readonly ConditionalWeakTable<PipelineAssemblyContext, RunState> States = new();

    /// <inheritdoc/>
    public int Priority => 100;

    /// <inheritdoc/>
    public bool CanAssemble(RunEntity run, CrewSnapshot snapshot) =>
        string.Equals(snapshot.TemplateName, SystemCrew.ReviewedTemplateName, StringComparison.Ordinal);

    /// <inheritdoc/>
    public GeefPipelineRunner<FinalizedDocument> Assemble(PipelineAssemblyContext context)
    {
        if (context.Run.OrderId is not { } orderId)
            throw new DirectPathException(DirectPathException.NoOrder);
        var roles = RequireComplete(context.Snapshot);

        var review = reviewOptions.Value;
        var style = styleOptions.Value;
        var direct = directOptions.Value;
        var run = context.Run;
        var loggers = context.LoggerFactory;
        var domain = context.Snapshot.CrewDomain ?? ModelDomain.General;

        var ledger = new ReviewLedger(run.Id, review, style, time ?? TimeProvider.System);
        var factChecks = new FactCheckLedger();
        var caller = new RoleCaller(context.LlmClientResolver, gate, ledger, SlotFallback.For, domain, context.PricingCatalog,
            context.CostAccumulator, loggers.CreateLogger<RoleCaller>());

        var grounding = new ReviewedGroundingStep(
            new OrderGroundingStep(
                run.Id, orderId, run.SeedDraftText, context.ScopeFactory, sourceOptions.Value, context.WarningSink,
                loggers.CreateLogger<OrderGroundingStep>(), run.OrderVersion, revisionHint: run.RevisionHint),
            run, context.ScopeFactory, availability, ledger, loggers.CreateLogger<ReviewedGroundingStep>());
        var writer = new DirectWriterExecutor(
            context.Snapshot.Executor, context.LlmClientResolver, context.PricingCatalog, context.CostAccumulator,
            context.WarningSink, run.Id, loggers.CreateLogger<DirectWriterExecutor>(), WriterNotesSources.For(direct), ledger, review);
        var styleEditor = new StyleEditor(roles[SystemCrew.StyleEditorName], context.LlmClientResolver, gate, ledger, ledger, style,
            context.PricingCatalog, context.CostAccumulator, loggers.CreateLogger<StyleEditor>());
        var takesOverSeed = !string.IsNullOrWhiteSpace(run.SeedDraftText) && string.IsNullOrWhiteSpace(run.RevisionHint);
        var execution = new RoundExecutor(writer, styleEditor, ledger, review, takesOverSeed, context.WarningSink, context.EventSink,
            run.Id, loggers.CreateLogger<RoundExecutor>());

        var strategyAdvisor = new StrategyAdvisor(roles[SystemCrew.StrategyAdvisorName], caller, ledger, review, context.WarningSink,
            run.Id, loggers.CreateLogger<StrategyAdvisor>());
        var iterationAdvisor = new IterationAdvisor(roles[SystemCrew.IterationAdvisorName], caller, ledger, review, context.WarningSink,
            context.EventSink, run.Id, loggers.CreateLogger<IterationAdvisor>());

        var settlement = new StyleRoundSettlement(ledger, factChecks, review, style, loggers.CreateLogger<StyleRoundSettlement>());
        var evaluation = new StagedEvaluationStrategy(ledger, settlement, context.WarningSink, context.EventSink, run.Id,
            loggers.CreateLogger<StagedEvaluationStrategy>());
        var policy = new ReviewRoundsPolicy(ledger, review, style, direct, loggers.CreateLogger<ReviewRoundsPolicy>());

        IReviewer Check(IReviewer inner, FindingSource source) => new PhaseScopedReviewer(inner, ReviewPhase.Check, ledger, source);
        IReviewer Recorded(IReviewer inner, FindingSource source) => Check(
            new LedgerRecordingReviewer(inner, source, ledger, factChecks, loggers.CreateLogger<LedgerRecordingReviewer>()), source);
        IReviewer Style(IReviewer inner) => new PhaseScopedReviewer(inner, ReviewPhase.Style, ledger, null);

        var runner = AtelierPipelineFactory.BuildReviewed(
            context.Snapshot, grounding, execution,
            profile => profile.Name switch
            {
                DeterministicChecksReviewer.ReviewerName => Recorded(new DeterministicChecksReviewer(), FindingSource.Checks),
                SourceFactCheckReviewer.ReviewerName => Recorded(FactReviewer(context, profile, factChecks, ledger), FindingSource.Facts),
                SystemCrew.RequirementsReviewName => Check(
                    new RequirementsReviewer(profile, caller, ledger, review, direct, loggers.CreateLogger<RequirementsReviewer>()),
                    FindingSource.Requirements),
                SystemCrew.ReaderReviewName => Check(
                    new ReaderReviewer(profile, caller, ledger, review, loggers.CreateLogger<ReaderReviewer>()), FindingSource.Reader),
                SystemCrew.StyleGuardName => Style(new StyleGuardReviewer(style, ledger, loggers.CreateLogger<StyleGuardReviewer>())),
                SystemCrew.FidelityReviewName => Style(
                    new FidelityReviewer(profile, caller, ledger, review, style, loggers.CreateLogger<FidelityReviewer>())),
                _ => null,
            },
            evaluation, policy, new ChampionFinalizer(ledger, loggers.CreateLogger<ChampionFinalizer>()),
            strategyAdvisor, iterationAdvisor, AtelierPipelineFactory.ReviewedAdvisorBudget(), loggers, [context.EventSink]);

        States.AddOrUpdate(context, new RunState(ledger, factChecks));
        return runner;
    }

    /// <inheritdoc/>
    public async Task OnRunFinishedAsync(PipelineAssemblyContext context, GeefPipelineResult<FinalizedDocument> result, CancellationToken ct)
    {
        if (!States.TryGetValue(context, out var state))
            return;
        var ledger = state.Ledger;
        await ReportWarningsAsync(context, ledger, ct);

        var text = result.Output?.Markdown ?? string.Empty;
        var finalContext = result.FinalContext;
        var constraints = finalContext is not null && finalContext.TryGet(AtelierContextKeys.OrderConstraints, out var c) && c is not null
            ? c
            : OrderConstraints.None;
        ReadEvidence? evidence = finalContext is not null && finalContext.TryGet(AtelierContextKeys.ReadEvidence, out var e) ? e : null;

        IReadOnlyList<RunSourceUsageEntity> usages;
        await using (var scope = context.ScopeFactory.CreateAsyncScope())
        {
            usages = await scope.ServiceProvider.GetRequiredService<ISourceRepository>().ListRunUsagesAsync(context.Run.Id, ct);
        }

        var delivered = result.ToDeliveredOutcome();
        var earlierVersion = await DirectPipelineAssembler.EarlierVersionAsync(context, ct);
        var changedText = !string.IsNullOrWhiteSpace(context.Run.RevisionHint) ? context.Run.SeedDraftText
            : ledger.Predecessor is { RestyleOnly: true } restyled ? restyled.ChangedText
            : null;
        var builder = new ReviewReportBuilder(ledger, context.Snapshot);

        RunReport report;
        if (ledger.Predecessor is { RestyleOnly: true, Report: { Review: { } checks } earlier })
        {
            var facts = Facts(finalContext, result, state, null) with { Revision = earlierVersion };
            var built = DirectReportBuilder.Build(constraints, text, usages, delivered.Iteration, result.TotalIterations, evidence, facts);
            report = built with
            {
                Checks = FindingAcceptance.Checks(text, constraints, earlier.Revision, ledger.Rubric?.Length),
                Revision = earlier.Revision,
                ReadEvidence = earlier.ReadEvidence,
                Notes = earlier.Notes,
                NotesStatus = earlier.NotesStatus,
                WriterNotes = earlier.WriterNotes,
                SourceQuotes = earlier.SourceQuotes,
                UnverifiedQuotes = earlier.UnverifiedQuotes,
                FactCheck = CarriedFacts(earlier.FactCheck, text),
                Corrections = earlier.Corrections,
                EarlierOpenPoints = earlier.EarlierOpenPoints,
                EarlierNeedsCheck = earlier.EarlierNeedsCheck,
                LookedUp = built.LookedUp || earlier.LookedUp,
                Review = builder.CaughtUp(checks, text, changedText),
            };
        }
        else
        {
            var facts = Facts(finalContext, result, state, builder.Build(text, changedText)) with { Revision = earlierVersion };
            report = DirectReportBuilder.Build(constraints, text, usages, delivered.Iteration, result.TotalIterations, evidence, facts);
        }

        await context.RunServices.GetRequiredService<IRunReportWriter>().WriteAsync(context.Run.Id, RunReportJson.Serialize(report), ct);
    }

    private static DirectRunFacts Facts(Geef.Sdk.Context.IRunContext? finalContext, GeefPipelineResult<FinalizedDocument> result,
        RunState state, RunReportReview? review)
    {
        var ledger = state.Ledger;
        var champion = ledger.Champion;
        OrderSourceBundle? bundle = finalContext is not null && finalContext.TryGet(AtelierContextKeys.OrderSources, out var b) ? b : null;
        FactMaterial? material = finalContext is not null && finalContext.TryGet(AtelierContextKeys.FactMaterial, out var m) ? m : null;
        FactCheckMode? mode = finalContext is not null && finalContext.TryGet(AtelierContextKeys.FactCheckMode, out var fm) ? fm : null;
        SourceArithmeticResult? arithmetic = finalContext is not null && finalContext.TryGet(AtelierContextKeys.SourceArithmetic, out var a) ? a : null;

        var firstRound = result.History.Records.FirstOrDefault(r => r.Iteration == 1)?.EvaluationResult.AllFindings
            .Where(f => f.Category == DeterministicChecksReviewer.FindingCategory && f.Severity >= Geef.Sdk.Results.FindingSeverity.Error)
            .Select(f => f.Metadata is not null && f.Metadata.TryGetValue(FactFindingMetadata.Code, out var code) ? code?.ToString() : null)
            .OfType<string>()
            .ToList();

        return new DirectRunFacts(
            champion?.Notes,
            bundle?.Sources,
            material,
            mode,
            state.FactChecks.Rounds,
            arithmetic,
            firstRound,
            Review: review,
            Lineage: ledger.Lineage,
            CheckedText: champion?.Text,
            DerivedLength: ledger.Rubric?.Length);
    }

    /// <summary>The fact check of the earlier version for a run that only caught up the style edit: passages the edit removed are no longer open.</summary>
    private static FactCheckSummary? CarriedFacts(FactCheckSummary? earlier, string delivered)
    {
        if (earlier is null)
            return null;
        var open = earlier.Open
            .Where(f => string.IsNullOrWhiteSpace(f.TextQuote) || QuoteVerifier.ContainsWholeWords(delivered, f.TextQuote))
            .ToList();
        var state = earlier.State == FactCheckState.OpenPoints && open.Count == 0 && earlier.NotShown == 0 ? FactCheckState.Checked : earlier.State;
        return earlier with { Open = open, State = state, Calls = 0 };
    }

    private static async Task ReportWarningsAsync(PipelineAssemblyContext context, ReviewLedger ledger, CancellationToken ct)
    {
        var sink = context.WarningSink;
        var delivered = ledger.Delivered;
        var style = delivered?.StyleState switch
        {
            StylePassState.PartlyApplied => (RunWarningCodes.StylePartlyApplied, ReviewWarningMessages.StylePartlyApplied),
            StylePassState.NotApplied => delivered.StyleReason switch
            {
                StylePassReasons.SwitchedOff => default((string, string)?),
                StylePassReasons.NotConfigured => (RunWarningCodes.StyleNotConfigured, ReviewWarningMessages.StyleNotConfigured),
                StylePassReasons.Credit => (RunWarningCodes.StyleNoCredit, ReviewWarningMessages.StyleNoCredit),
                StylePassReasons.Rejected => (RunWarningCodes.StyleRejected, ReviewWarningMessages.StyleRejected),
                StylePassReasons.Unverified => (RunWarningCodes.StyleUnverified, ReviewWarningMessages.StyleUnverified),
                _ => (RunWarningCodes.StyleNotApplied, ReviewWarningMessages.StyleNotApplied),
            },
            null => (RunWarningCodes.StyleNotApplied, ReviewWarningMessages.StyleNotApplied),
            _ => default((string, string)?),
        };
        if (style is var (code, message))
            await sink.ReportAsync(context.Run.Id, RunWarningSources.Style, code, message, ct: ct);

        var fullyChecked = ledger.Predecessor is { RestyleOnly: true, Report.Review: { } earlier }
            ? earlier.FullyChecked
            : ReviewRoundsPolicy.FullyChecked(ledger);
        if (!fullyChecked)
        {
            await sink.ReportAsync(context.Run.Id, RunWarningSources.Review, RunWarningCodes.NotFullyChecked,
                ReviewWarningMessages.NotFullyChecked, ct: ct);
        }
    }

    private SourceFactCheckReviewer FactReviewer(PipelineAssemblyContext context, ReviewerProfile profile, FactCheckLedger factChecks,
        ReviewLedger ledger)
    {
        var direct = directOptions.Value;
        var checker = new GatedFactChecker(
            new LlmFactChecker(context.LlmClientResolver, direct, context.PricingCatalog, context.CostAccumulator,
                context.LoggerFactory.CreateLogger<LlmFactChecker>()),
            gate, ledger);
        var writer = context.Snapshot.Executor;
        var domain = context.Snapshot.CrewDomain ?? ModelDomain.General;
        return new SourceFactCheckReviewer(profile, checker, factChecks,
            failed => FactCheckModelFallback.For(failed, writer.Provider, writer.Model, domain),
            direct, context.Run.Id, context.LoggerFactory.CreateLogger<SourceFactCheckReviewer>());
    }

    private static Dictionary<string, RoleProfile> RequireComplete(CrewSnapshot snapshot)
    {
        var checks = snapshot.Reviewers.Select(r => r.Name).ToHashSet(StringComparer.Ordinal);
        var roles = (snapshot.Roles ?? []).GroupBy(r => r.Name, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        if (SystemCrew.ReviewedTemplate.ReviewerProfileNames.Any(name => !checks.Contains(name))
            || SystemCrew.ReviewedTemplate.RoleProfileNames!.Any(name => !roles.ContainsKey(name)))
            throw new InvalidCrewSnapshotException(IncompleteSetupMessage);
        return roles;
    }

    private sealed record RunState(ReviewLedger Ledger, FactCheckLedger FactChecks);
}
