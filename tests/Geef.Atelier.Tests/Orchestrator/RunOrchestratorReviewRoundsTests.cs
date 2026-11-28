using Geef.Atelier.Application.Pricing;
using Geef.Atelier.Core.Configuration;
using Geef.Atelier.Core.Domain;
using Geef.Atelier.Core.Domain.Crew;
using Geef.Atelier.Core.Domain.Review;
using Geef.Atelier.Core.Domain.Warnings;
using Geef.Atelier.Infrastructure.Configuration;
using Geef.Atelier.Infrastructure.Llm;
using Geef.Atelier.Infrastructure.Persistence;
using Geef.Atelier.Infrastructure.Pipeline;
using Geef.Atelier.Infrastructure.Pipeline.Assembly;
using Geef.Atelier.Infrastructure.Pipeline.Review;
using Geef.Atelier.Infrastructure.Pricing;
using Geef.Atelier.Tests.Fakes;
using Geef.Atelier.Tests.Llm;
using Geef.Atelier.Tests.Persistence;
using Geef.Atelier.Tests.Web.Notifications;
using Geef.Sdk;
using Geef.Sdk.Context;
using Geef.Sdk.Events;
using Geef.Sdk.Middleware;
using Geef.Sdk.Providers;
using Geef.Sdk.Results;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SdkGeef = Geef.Sdk.Geef;
using SdkSeverity = Geef.Sdk.Results.FindingSeverity;

namespace Geef.Atelier.Tests.Orchestrator;

/// <summary>
/// What the orchestrator and the event sink store for a run with review rounds, whose delivered text need not be the text of any
/// iteration: the pipeline is scripted (the iterations carry a round kind and a round decision), the database is real.
/// </summary>
[Collection("Postgres")]
public sealed class RunOrchestratorReviewRoundsTests(PostgresFixture fixture)
{
    private const string Delivered = "the delivered mix of two versions";
    private const string StopSentence = "Two revisions in a row did not improve the text, so the best version so far was kept.";

    [Fact(Timeout = 60_000)]
    public async Task ConvergedRunStoresTheFinalizersTextAndIterationBeforeTheFinishingSteps()
    {
        var script = new Script(Converges: true, Decisions: [IterationDecisionCodes.First, IterationDecisionCodes.Rejected]);

        var (runId, assembler) = await RunToOutcomeAsync(script);

        var run = await LoadAsync(runId);
        Assert.Equal((RunStatus.Completed, (RunOutcome?)RunOutcome.Converged), (run.Status, run.Outcome));
        Assert.Equal((Delivered, (int?)1, (int?)6), (run.FinalText, run.DeliveredIteration, run.WordCount));
        Assert.Null(run.ErrorMessage);
        Assert.Equal(Delivered, assembler.TextAtFinish);
    }

    [Fact(Timeout = 60_000)]
    public async Task NonConvergedRunStoresTheStopSentenceOfTheFinalizer()
    {
        var script = new Script(Converges: false, Decisions: [IterationDecisionCodes.First, IterationDecisionCodes.Rejected]);

        var (runId, _) = await RunToOutcomeAsync(script);

        var run = await LoadAsync(runId);
        Assert.Equal((RunStatus.Failed, (RunOutcome?)RunOutcome.DeliveredWithOpenPoints), (run.Status, run.Outcome));
        Assert.Equal((Delivered, (int?)1, StopSentence), (run.FinalText, run.DeliveredIteration, run.ErrorMessage));
    }

    [Fact(Timeout = 60_000)]
    public async Task IterationsAndFindingsKeepKindDecisionCriterionAndDisposition()
    {
        var script = new Script(Converges: true, Decisions: [IterationDecisionCodes.First, IterationDecisionCodes.Accepted]);

        var (runId, _) = await RunToOutcomeAsync(script);

        await using var db = fixture.NewContext();
        var iterations = await db.Iterations.AsNoTracking().Where(i => i.RunId == runId).OrderBy(i => i.IterationNumber).ToListAsync();
        Assert.Equal(["Draft", "Revision"], iterations.Select(i => i.Kind!));
        Assert.Equal(["first", "accepted"], iterations.Select(i => i.Decision!));
        var finding = await db.Findings.AsNoTracking().SingleAsync(f => f.IterationId == iterations[0].Id);
        Assert.Equal(("C2", "Blocking"), (finding.CriterionId, finding.Disposition));
    }

    [Fact(Timeout = 60_000)]
    public async Task CostsAreKeptPerActorAndRecordsWithoutAnIterationCountForTheLatestOne()
    {
        var script = new Script(Converges: true, Decisions: [IterationDecisionCodes.First, IterationDecisionCodes.Accepted]);

        var (runId, _) = await RunToOutcomeAsync(script);

        await using var db = fixture.NewContext();
        var iterations = await db.Iterations.AsNoTracking().Where(i => i.RunId == runId).OrderBy(i => i.IterationNumber).ToListAsync();
        Assert.Equal(((decimal?)0.02m, (decimal?)0.01m, (decimal?)null),
            (iterations[0].AdvisorsCostEur, iterations[0].ExecutorCostEur, iterations[0].ReviewersTotalCostEur));
        Assert.Equal(((decimal?)null, (decimal?)0.04m, (decimal?)0.005m),
            (iterations[1].AdvisorsCostEur, iterations[1].ExecutorCostEur, iterations[1].ReviewersTotalCostEur));
        Assert.Equal(((int?)40, (int?)20), (iterations[1].ExecutorInputTokens, iterations[1].ExecutorOutputTokens));
        Assert.Equal(5, await db.IterationActorCosts.CountAsync(c => iterations.Select(i => i.Id).Contains(c.IterationId)));
        var run = await LoadAsync(runId);
        Assert.Equal((107, (decimal?)0.075m, (decimal?)0.075m), (run.TokensTotal, run.LlmCostEur, run.TotalCostEur));
    }

    [Fact(Timeout = 60_000)]
    public async Task RunThatBreaksAfterAnAdoptedVersionDeliversThatVersionWithOpenPoints()
    {
        var script = new Script(Converges: false, ThrowAt: 3,
            Decisions: [IterationDecisionCodes.First, IterationDecisionCodes.Rejected]);

        var (runId, _) = await RunToOutcomeAsync(script);

        var run = await LoadAsync(runId);
        Assert.Equal((RunStatus.Failed, (RunOutcome?)RunOutcome.DeliveredWithOpenPoints), (run.Status, run.Outcome));
        Assert.Equal(("version 1", (int?)1, (int?)2), (run.FinalText, run.DeliveredIteration, run.WordCount));
        Assert.Equal(ReviewWarningMessages.StoppedEarly, run.ErrorMessage);
        Assert.NotNull(run.CompletedAt);
        Assert.True(run.TokensTotal > 0);
        await using var db = fixture.NewContext();
        var warning = await db.RunWarnings.AsNoTracking().SingleAsync(w => w.RunId == runId && w.Code == RunWarningCodes.StoppedEarly);
        Assert.Equal((RunWarningSources.Run, ReviewWarningMessages.StoppedEarly), (warning.Source, warning.Message));
    }

    [Fact(Timeout = 60_000)]
    public async Task RunThatBreaksWithoutAnAdoptedVersionFailsAsBefore()
    {
        var script = new Script(Converges: false, ThrowAt: 2, Decisions: []);

        var (runId, _) = await RunToOutcomeAsync(script);

        var run = await LoadAsync(runId);
        Assert.Equal((RunStatus.Failed, (RunOutcome?)RunOutcome.Failed), (run.Status, run.Outcome));
        Assert.Null(run.FinalText);
        await using var db = fixture.NewContext();
        Assert.False(await db.RunWarnings.AnyAsync(w => w.RunId == runId && w.Code == RunWarningCodes.StoppedEarly));
    }

    [Fact(Timeout = 60_000)]
    public async Task RestartBetweenTheEndOfThePipelineAndTheSavedTextDeliversTheAdoptedVersion()
    {
        Guid runId;
        await using (var db = fixture.NewContext())
        {
            runId = await new RunPersistenceService(db).CreateRunAsync(Briefing(), crewSnapshotJson: TestCrewSnapshots.RunnableJson);
            await db.Runs.Where(r => r.Id == runId).ExecuteUpdateAsync(s => s
                .SetProperty(r => r.Status, RunStatus.Completed)
                .SetProperty(r => r.CompletedAt, DateTimeOffset.UtcNow));
            db.Iterations.AddRange(
                Iteration(runId, 1, "version one", IterationDecisionCodes.First),
                Iteration(runId, 2, "version two", IterationDecisionCodes.Rejected),
                Iteration(runId, 3, "unused style edit", IterationDecisionCodes.StyleNotUsed));
            await db.SaveChangesAsync();
        }

        await using var host = new OrchestratorTestHost(fixture, new FakeLlmClient());
        await host.StartAsync();
        var run = await WaitForOutcomeAsync(runId);

        Assert.Equal(((RunOutcome?)RunOutcome.DeliveredWithOpenPoints, "version one", (int?)1),
            (run.Outcome, run.FinalText, run.DeliveredIteration));
    }

    [Fact(Timeout = 60_000)]
    public async Task TheSinkLeavesTheTextOfARunWithReviewRoundsToTheCallerOfThePipeline()
    {
        Guid runId;
        await using (var db = fixture.NewContext())
            runId = await new RunPersistenceService(db).CreateRunAsync(Briefing());
        var sink = new PostgresEventSink(runId, fixture.NewScopeFactory(), new NoOpRunNotifier(), NullLogger.Instance);
        var script = new Script(Converges: true, Decisions: [IterationDecisionCodes.First]);
        var runner = AtelierPipelineFactory.BuildWithProviders(
            new TestLoopGrounding(), new ScriptedWriter(script, new RunCostAccumulator()), [new ScriptedReviewer(script, sink, runId)],
            new ScriptedFinalizer(), Options.Create(new ConvergenceOptions()), additionalSinks: [sink]);

        var result = await runner.RunAsync("b", CancellationToken.None);

        Assert.True(result.Success);
        var run = await LoadAsync(runId);
        Assert.Equal((RunStatus.Completed, (string?)null, (int?)null), (run.Status, run.FinalText, run.WordCount));
        Assert.NotNull(run.CompletedAt);
    }

    private static IterationEntity Iteration(Guid runId, int number, string text, string decision) => new()
    {
        Id = Guid.NewGuid(), RunId = runId, IterationNumber = number, ArtifactText = text, CreatedAt = DateTimeOffset.UtcNow,
        Decision = decision,
    };

    private static string Briefing() => $"Review rounds persistence test {Guid.NewGuid():N}.";

    private async Task<(Guid RunId, ScriptedAssembler Assembler)> RunToOutcomeAsync(Script script)
    {
        var briefing = Briefing();
        Guid runId;
        await using (var db = fixture.NewContext())
            runId = await new RunPersistenceService(db).CreateRunAsync(briefing, crewSnapshotJson: TestCrewSnapshots.RunnableJson);

        var assembler = new ScriptedAssembler(briefing, script, fixture);
        await using var host = new OrchestratorTestHost(fixture, new FakeLlmClient(), configureServices: services =>
        {
            services.Configure<CostTrackingOptions>(o => o.Enabled = true);
            services.AddSingleton<IPipelineAssembler>(assembler);
        });
        await host.StartAsync();
        await WaitForOutcomeAsync(runId);
        await host.StopAsync();
        return (runId, assembler);
    }

    private async Task<RunEntity> LoadAsync(Guid runId)
    {
        await using var db = fixture.NewContext();
        return await db.Runs.AsNoTracking().SingleAsync(r => r.Id == runId);
    }

    private async Task<RunEntity> WaitForOutcomeAsync(Guid runId)
    {
        var deadline = DateTime.UtcNow.AddSeconds(40);
        while (true)
        {
            var run = await LoadAsync(runId);
            if (run.Outcome is not null || DateTime.UtcNow > deadline)
                return run;
            await Task.Delay(100);
        }
    }

    private sealed record Script(bool Converges, IReadOnlyList<string> Decisions, int? ThrowAt = null);

    private sealed class ScriptedAssembler(string briefing, Script script, PostgresFixture database) : IPipelineAssembler
    {
        public string? TextAtFinish { get; private set; }

        public int Priority => 1000;

        public bool CanAssemble(RunEntity run, CrewSnapshot snapshot) => run.BriefingText == briefing;

        public GeefPipelineRunner<FinalizedDocument> Assemble(PipelineAssemblyContext context)
        {
            var builder = SdkGeef.CreatePipeline<FinalizedDocument>()
                .UseGrounding(new TestLoopGrounding())
                .UseExecution(new ScriptedWriter(script, context.CostAccumulator!))
                .AddReviewer(new ScriptedReviewer(script, context.EventSink, context.Run.Id))
                .UseFinalizer(new ScriptedFinalizer())
                .UseConvergencePolicy(ConvergencePolicyBuilder.Build(new ConvergenceOptions(),
                    new ConvergencePolicyOverride(script.ThrowAt ?? 2, AbortOnCritical: false, DetectRegression: false, StagnationThreshold: 10)))
                .UseEvaluationStrategy(EvaluationStrategyMapper.Map(EvaluationStrategy.Parallel))
                .UseMiddleware(new ExceptionHandlingMiddleware())
                .AddEventSink(context.EventSink);
            builder.EnableBestEffortOnNonConvergence();
            return builder.Build();
        }

        public async Task OnRunFinishedAsync(PipelineAssemblyContext context, GeefPipelineResult<FinalizedDocument> result, CancellationToken ct)
        {
            await using var db = database.NewContext();
            TextAtFinish = await db.Runs.Where(r => r.Id == context.Run.Id).Select(r => r.FinalText).SingleAsync(ct);
        }
    }

    private sealed class ScriptedWriter(Script script, ICostAccumulator costs) : IExecutionStep
    {
        public Task<ExecutionResult> RunAsync(IRunContext context, CancellationToken cancellationToken)
        {
            var iteration = context.GetRequired(GeefKeys.CurrentIteration);
            if (iteration == script.ThrowAt)
                throw new InvalidOperationException("scripted failure");

            costs.RecordActorCost(iteration, ActorType.Executor, "writer", "m", 10, 5, 0.01m);
            if (iteration == 1)
                costs.RecordActorCost(1, ActorType.Advisor, "strategy-advisor", "m", 20, 10, 0.02m);
            else
            {
                costs.RecordActorCost(iteration, ActorType.StyleEditor, "style-editor", "m", 30, 15, 0.03m);
                costs.RecordActorCost(99, ActorType.Reviewer, "reader-review", "m", 1, 1, 0.005m);
            }

            var updated = context
                .Set(AtelierContextKeys.CurrentDraft, $"version {iteration}")
                .Set(AtelierContextKeys.RoundKind, iteration == 1 ? RoundKind.Draft : RoundKind.Revision)
                .Set(AtelierContextKeys.TokenUsage, new LlmTokenUsage { InputTokens = 10, OutputTokens = 5 });
            return Task.FromResult(new ExecutionResult { UpdatedContext = updated, Notes = [] });
        }
    }

    private sealed class ScriptedReviewer(Script script, IGeefEventSink sink, Guid runId) : IReviewer
    {
        public string Name => "scripted-review";

        public int Priority => 0;

        public async Task<ReviewResult> ReviewAsync(IRunContext context, CancellationToken cancellationToken)
        {
            var iteration = context.GetRequired(GeefKeys.CurrentIteration);
            if (iteration <= script.Decisions.Count)
            {
                await sink.PublishAsync(new RoundDecidedEvent(runId.ToString(), iteration,
                    context.GetRequired(AtelierContextKeys.RoundKind), script.Decisions[iteration - 1], DateTimeOffset.UtcNow), cancellationToken);
            }

            var approve = script.Converges && iteration > 1;
            return new ReviewResult
            {
                ReviewerName = Name,
                Decision = approve ? ReviewDecision.Approved : ReviewDecision.Rejected,
                Findings = approve
                    ? []
                    :
                    [
                        new Finding
                        {
                            ReviewerName = Name,
                            Fingerprint = $"{Name}:{iteration}",
                            Message = $"open point {iteration}",
                            Severity = SdkSeverity.Error,
                            Category = "review",
                            ArtifactReference = "draft",
                            Metadata = new Dictionary<string, object>
                            {
                                [ReviewFindingMetadata.Criterion] = "C2",
                                [ReviewFindingMetadata.Disposition] = nameof(FindingDisposition.Blocking),
                            },
                        },
                    ],
                Duration = TimeSpan.Zero,
            };
        }
    }

    private sealed class ScriptedFinalizer : IFinalizer<FinalizedDocument>
    {
        public Task<FinalizeResult<FinalizedDocument>> FinalizeAsync(IRunContext context, CancellationToken cancellationToken) =>
            Task.FromResult(new FinalizeResult<FinalizedDocument>
            {
                Output = new FinalizedDocument
                {
                    Markdown = Delivered,
                    IterationCount = context.GetRequired(GeefKeys.CurrentIteration),
                    DeliveredIteration = 1,
                    StopMessage = StopSentence,
                },
                FinalContext = context,
                Summary = "scripted",
            });
    }
}
