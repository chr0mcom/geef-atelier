using System.Text.Json;
using Geef.Atelier.Application.Orders;
using Geef.Atelier.Core.Configuration;
using Geef.Atelier.Core.Domain;
using Geef.Atelier.Core.Domain.Reports;
using Geef.Atelier.Core.Domain.Review;
using Geef.Atelier.Core.Domain.Warnings;
using Geef.Atelier.Core.Domain.FactCheck;
using Geef.Atelier.Core.Domain.Orders;
using Geef.Atelier.Tests.EndToEnd.Fakes;
using Geef.Atelier.Tests.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Geef.Atelier.Tests.EndToEnd;

/// <summary>
/// What the end-to-end tests of the path with review rounds share: a host with the settings as they ship (fact check in report mode,
/// writer's notes on) and review rounds for one user, orders through the real order service and the stored run with its iterations,
/// findings, warnings and costs.
/// </summary>
internal static class ReviewedEndToEnd
{
    public const string Request =
        "Write a short information text about the harbour museum for its weekend visitors.\n"
        + "Please also cover what visitors should bring for the guided tour.";

    public static Task<AtelierEndToEndHost> StartAsync(PostgresFixture postgres, string user,
        Action<IServiceCollection>? configure = null) =>
        AtelierEndToEndHost.StartAsync(postgres, services =>
        {
            AtelierEndToEndHost.ReviewedFor(user)(services);
            services.PostConfigure<DirectOptions>(o =>
            {
                o.FactCheckMode = FactCheckMode.Report;
                o.WriterNotes = true;
            });
            services.PostConfigure<OrderOptions>(o => o.Revise = ReviseMode.On);
            configure?.Invoke(services);
        });

    public static async Task<(Guid OrderId, RunEntity Run)> OrderAsync(this AtelierEndToEndHost host, string user, string request = Request)
    {
        var submission = await host.SubmitOrderAsync(new SubmitOrderRequest(request, user, OrderEntry.Web, null));
        await host.WaitForOrderFinishedAsync(submission.OrderId);
        return (submission.OrderId, await host.LatestRunAsync(submission.OrderId));
    }

    public static Task<RunEntity> LatestRunAsync(this AtelierEndToEndHost host, Guid orderId) =>
        host.QueryAsync(db => db.Runs.AsNoTracking().Where(r => r.OrderId == orderId)
            .OrderByDescending(r => r.OrderVersion).FirstAsync());

    public static Task<List<IterationEntity>> IterationsAsync(this AtelierEndToEndHost host, Guid runId) =>
        host.QueryAsync(db => db.Iterations.AsNoTracking().Where(i => i.RunId == runId).OrderBy(i => i.IterationNumber).ToListAsync());

    public static Task<List<FindingEntity>> FindingsAsync(this AtelierEndToEndHost host, Guid runId) =>
        host.QueryAsync(db => db.Findings.AsNoTracking()
            .Where(f => db.Iterations.Any(i => i.Id == f.IterationId && i.RunId == runId)).ToListAsync());

    public static async Task<List<string>> WarningCodesAsync(this AtelierEndToEndHost host, Guid runId) =>
        (await host.QueryAsync(db => db.Set<RunWarningEntity>().AsNoTracking().Where(w => w.RunId == runId)
            .Select(w => w.Code).ToListAsync())).OrderBy(c => c, StringComparer.Ordinal).ToList();

    public static RunReport Report(this RunEntity run) =>
        RunReportJson.TryParse(run.ReportJson) ?? throw new InvalidOperationException($"Run {run.Id} has no readable report.");

    public static Task<OrderResult> ResultAsync(this AtelierEndToEndHost host, Guid orderId, string user) =>
        host.WithScopeAsync(async sp => (await sp.GetRequiredService<IOrderService>().GetResultAsync(orderId, user))!);

    /// <summary>The roles of the recorded calls since <paramref name="from"/>, in order of arrival.</summary>
    public static List<LlmRole> Roles(this AtelierEndToEndHost host, int from = 0) =>
        host.Llm.Calls.Skip(from).Select(c => c.Role).ToList();

    public static int Count(this IEnumerable<LlmRole> roles, LlmRole role) => roles.Count(r => r == role);

    /// <summary>The first sentence of <see cref="ScriptedReviewDefaults.ReviewedDraft"/>, a passage of every version built from it.</summary>
    public const string FirstSentence = "The harbour museum welcomes visitors every weekend morning.";

    public static ProposedVerdict Met(string criterion, string evidence = FirstSentence) =>
        new(criterion, "met", evidence, null, null, "The quoted passage does it.");

    public static ProposedVerdict Violated(string criterion, string missing) =>
        new(criterion, "violated", null, null, missing, "It is missing: " + missing);

    public static ProposedEarlierStatus Resolved(string finding) => new(finding, "resolved", null);

    public static ProposedEarlierStatus StillThere(string finding, string missing) => new(finding, "still_there", null, missing);

    public static ScriptedAnswer Requirements(IReadOnlyList<ProposedVerdict> verdicts, params ProposedEarlierStatus[] earlier) =>
        ScriptedAnswer.Content(JsonSerializer.Serialize(new RequirementsAnswer(verdicts, [], [], earlier)));

    /// <summary>The ids of the earlier findings a recheck prompt asks about.</summary>
    public static List<string> EarlierIds(this RecordedLlmCall call)
    {
        var prompt = call.UserPrompt;
        var start = prompt.IndexOf("<earlier_findings>", StringComparison.Ordinal);
        var end = prompt.IndexOf("</earlier_findings>", StringComparison.Ordinal);
        return start < 0 || end < start
            ? []
            : prompt[start..end].Split('\n').Select(l => l.Trim()).Where(l => l.Length > 1 && l[0] == 'F' && char.IsDigit(l[1]))
                .Select(l => l.Split(' ')[0]).ToList();
    }

    public static string FactFindings(params (string Quote, string Why)[] findings) =>
        JsonSerializer.Serialize(new
        {
            findings = findings.Select(f => new
            {
                kind = "unsupported", text_quote = f.Quote, what_is_wrong = f.Why, instruction_quote = (string?)null,
                material_quote = (string?)null, material_quote_2 = (string?)null,
            }),
        });

    public static List<RecordedLlmCall> WriterCalls(this AtelierEndToEndHost host) => host.Llm.CallsFor(LlmRole.Executor).ToList();

    public static string? ReasoningEffort(this RecordedLlmCall call) =>
        call.Body().TryGetProperty("reasoning_effort", out var effort) && effort.ValueKind == JsonValueKind.String ? effort.GetString() : null;
}
