using System.Diagnostics;
using Geef.Atelier.Core.Domain;
using Geef.Atelier.Core.Domain.Crew;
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
    public async Task The_update_query_counts_exactly_the_runs_that_wait_or_run()
    {
        var query = await QueryOfAsync("cli-proxy-selfupdate.sh", "atelier_runs_check", "#open-runs 0");
        var before = Count(await QueryAsync(query));
        var runs = new[]
        {
            Run(RunStatus.Pending, null, null), Run(RunStatus.Running, null, null), Run(RunStatus.Completed, Newest, null),
            Run(RunStatus.Failed, Newest, null), Run(RunStatus.Aborted, Newest, null),
        };
        await AddAsync(runs, []);
        try
        {
            Assert.Equal(before + 2, Count(await QueryAsync(query)));
        }
        finally
        {
            await RemoveAsync(runs);
        }
    }

    private static int Count(IReadOnlyList<string> rows) =>
        int.Parse(Assert.Single(rows)["#open-runs ".Length..], System.Globalization.CultureInfo.InvariantCulture);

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
