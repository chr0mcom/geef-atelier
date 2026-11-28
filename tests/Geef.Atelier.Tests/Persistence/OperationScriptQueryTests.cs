using System.Diagnostics;
using Geef.Atelier.Core.Domain;
using Geef.Atelier.Core.Domain.Crew;
using Geef.Atelier.Core.Domain.Orders;
using Geef.Atelier.Core.Domain.Reports;
using Geef.Atelier.Core.Domain.Review;
using Geef.Atelier.Core.Domain.Warnings;
using Geef.Atelier.Tests.Orders;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Geef.Atelier.Tests.Persistence;

/// <summary>
/// The read-only queries of the operation scripts against the migrated schema and a report as Atelier stores it. The script tests
/// stand in a fake for the database, so only these tests notice a renamed column or another form of the report. The scripts are
/// only sourced: their query functions run with a shell function in place of <c>docker</c> that writes the query to a file.
/// </summary>
[Collection("Postgres")]
public sealed class OperationScriptQueryTests(PostgresFixture fixture)
{
    private static readonly DateTimeOffset Newest = new(2999, 1, 1, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task The_watch_query_reads_the_state_of_the_final_style_edit_and_the_warnings_of_reviewed_runs()
    {
        var applied = Run(RunStatus.Completed, Newest.AddMinutes(1), Report(StylePassState.Applied));
        var noCredit = Run(RunStatus.Completed, Newest.AddMinutes(2), Report(StylePassState.NotApplied));
        var failed = Run(RunStatus.Failed, Newest.AddMinutes(3), null);
        var other = Run(RunStatus.Completed, Newest.AddMinutes(4), "{}", SystemCrew.DirectTemplateName);
        await AddAsync([applied, noCredit, failed, other],
            [Warning(noCredit, RunWarningCodes.StyleNoCredit), Warning(noCredit, RunWarningCodes.ReviewerFailed)]);
        try
        {
            var rows = await QueryAsync(await QueryOfAsync("atelier-watch.sh", "load_review_rows", "#watch-review-ok"));

            Assert.Equal("#watch-review-ok", rows[0]);
            Assert.Contains($"ended|{Short(failed)}|Failed|-|", rows);
            Assert.Contains($"done|{Short(noCredit)}|Completed|NotApplied|review.reviewer_failed,style.no_credit", rows);
            Assert.Contains($"done|{Short(applied)}|Completed|Applied|", rows);
            Assert.Contains($"credit|{Short(noCredit)}|no_credit", rows);
            Assert.DoesNotContain(rows, r => r.Contains(Short(other), StringComparison.Ordinal));
        }
        finally
        {
            await RemoveAsync([applied, noCredit, failed, other]);
        }
    }

    [Fact]
    public async Task The_watch_query_closes_the_credit_case_after_a_later_applied_edit_and_ignores_reports_it_does_not_need()
    {
        var noCredit = Run(RunStatus.Completed, Newest.AddMinutes(11), Report(StylePassState.NotApplied));
        var applied = Run(RunStatus.Completed, Newest.AddMinutes(12), Report(StylePassState.PartlyApplied));
        var recent = Enumerable.Range(13, 3).Select(m => Run(RunStatus.Completed, Newest.AddMinutes(m), Report(StylePassState.Applied))).ToList();
        var unreadable = Run(RunStatus.Completed, Newest.AddMinutes(-100_000), "not json");
        RunEntity[] runs = [noCredit, applied, .. recent, unreadable];
        await AddAsync(runs, [Warning(noCredit, RunWarningCodes.StyleNoCredit)]);
        try
        {
            var rows = await QueryAsync(await QueryOfAsync("atelier-watch.sh", "load_review_rows", "#watch-review-ok"));

            Assert.Contains($"credit|{Short(noCredit)}|applied", rows);
            Assert.Equal(3, rows.Count(r => r.StartsWith("done|", StringComparison.Ordinal)));
            Assert.Equal(3, rows.Count(r => r.StartsWith("ended|", StringComparison.Ordinal)));
        }
        finally
        {
            await RemoveAsync(runs);
        }
    }

    [Fact]
    public async Task The_update_query_counts_exactly_the_runs_that_wait_or_run()
    {
        var query = await QueryOfAsync("cli-proxy-selfupdate.sh", "atelier_runs_check", "#open-runs 0 0");
        var before = Count(await QueryAsync(query));
        var runs = new[]
        {
            Run(RunStatus.Pending, null, null), Run(RunStatus.Running, null, null), Run(RunStatus.Completed, Newest, null),
            Run(RunStatus.Failed, Newest, null), Run(RunStatus.Aborted, Newest, null),
        };
        var orders = new[] { Order(OrderState.Analyzing), Order(OrderState.NeedsInput), Order(OrderState.Ready) };
        await AddAsync(runs, []);
        await using (var db = fixture.NewContext())
        {
            db.Orders.AddRange(orders);
            await db.SaveChangesAsync();
        }
        try
        {
            Assert.Equal((before.Runs + 2, before.Intake + 1), Count(await QueryAsync(query)));
        }
        finally
        {
            await RemoveAsync(runs);
            await using var db = fixture.NewContext();
            var ids = orders.Select(o => o.Id).ToList();
            await db.Orders.Where(o => ids.Contains(o.Id)).ExecuteDeleteAsync();
        }
    }

    private static (int Runs, int Intake) Count(IReadOnlyList<string> rows)
    {
        var parts = Assert.Single(rows).Split(' ');
        Assert.Equal("#open-runs", parts[0]);
        return (int.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture),
            int.Parse(parts[2], System.Globalization.CultureInfo.InvariantCulture));
    }

    private static string Short(RunEntity run) => run.Id.ToString()[..8];

    private static string Report(StylePassState state) =>
        RunReportJson.Serialize(ReviewViewData.Report(ReviewViewData.Review(style: ReviewViewData.Style(state))));

    private static RunEntity Run(RunStatus status, DateTimeOffset? completed, string? report,
        string template = SystemCrew.ReviewedTemplateName) => new()
    {
        Id = Guid.NewGuid(),
        CreatedAt = DateTimeOffset.UtcNow,
        Status = status,
        BriefingText = "A note.",
        CompletedAt = completed,
        CrewTemplateName = template,
        ReportJson = report,
    };

    private static OrderEntity Order(OrderState state) => new()
    {
        Id = Guid.NewGuid(), CreatedByUser = "query-user", RequestText = "A note.", State = state, Entry = OrderEntry.Web,
        CreatedAt = DateTimeOffset.UtcNow, UpdatedAt = DateTimeOffset.UtcNow,
    };

    private static RunWarningEntity Warning(RunEntity run, string code) => new()
    {
        Id = Guid.NewGuid(), RunId = run.Id, Source = RunWarningSources.Review, Code = code, Message = "m", CreatedAt = DateTimeOffset.UtcNow,
    };

    private async Task AddAsync(IReadOnlyList<RunEntity> runs, IReadOnlyList<RunWarningEntity> warnings)
    {
        await using var db = fixture.NewContext();
        db.Runs.AddRange(runs);
        await db.SaveChangesAsync();
        db.RunWarnings.AddRange(warnings);
        await db.SaveChangesAsync();
    }

    private async Task RemoveAsync(IReadOnlyList<RunEntity> runs)
    {
        var ids = runs.Select(r => r.Id).ToList();
        await using var db = fixture.NewContext();
        await db.Runs.Where(r => ids.Contains(r.Id)).ExecuteDeleteAsync();
    }

    private async Task<IReadOnlyList<string>> QueryAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(fixture.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await using var reader = await command.ExecuteReaderAsync();
        var rows = new List<string>();
        while (await reader.ReadAsync())
            rows.Add(reader.GetString(0));
        return rows;
    }

    private static async Task<string> QueryOfAsync(string script, string function, string answer)
    {
        var start = new ProcessStartInfo("bash")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        start.ArgumentList.Add("-c");
        start.ArgumentList.Add("docker() { printf '%s' \"${@: -1}\" >&3; printf '%s\\n' \"$ANSWER\"; }; source \"$SCRIPT\"; "
            + $"exec 3>&1; {function} >/dev/null");
        start.Environment["SCRIPT"] = Path.Combine(RepoRoot(), "scripts", script);
        start.Environment["ANSWER"] = answer;
        using var process = Process.Start(start)!;
        var output = await process.StandardOutput.ReadToEndAsync();
        var errors = await process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        Assert.True(process.ExitCode == 0 && output.StartsWith("select ", StringComparison.Ordinal), $"{process.ExitCode}: {errors} {output}");
        return output;
    }

    private static string RepoRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Geef.Atelier.slnx")))
            directory = directory.Parent;
        return directory?.FullName ?? throw new InvalidOperationException("The repository root was not found.");
    }
}
