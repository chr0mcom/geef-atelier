using Geef.Atelier.Application.Orders;
using Geef.Atelier.Core.Domain.Orders;
using Geef.Atelier.Tests.Persistence;
using Microsoft.EntityFrameworkCore;
using static Geef.Atelier.Tests.EndToEnd.ReviewedEndToEnd;

namespace Geef.Atelier.Tests.EndToEnd;

/// <summary>
/// Reports stored by earlier versions and runs without a report stay readable over the real wiring: the result service and the MCP
/// tool answer, and a report with a review part that lacks its lists is read as well.
/// </summary>
[Collection(EndToEndCollection.Name)]
[Trait("Category", "EndToEnd")]
public sealed class StoredReportsEndToEndTests(PostgresFixture postgres)
{
    private const string User = "e2e-reviewed-stored";

    private const string SchemaOne =
        """{"schemaVersion":1,"kind":"direct","constraints":{},"checks":[{"code":"empty","passed":true,"blocking":true,"message":"The text has 4 words."}],"placeholders":[],"sources":[],"deliveredIteration":1,"iterations":1,"notes":[]}""";

    private const string SchemaTwo =
        """{"schemaVersion":2,"kind":"direct","constraints":{},"checks":[],"placeholders":[],"sources":[],"deliveredIteration":1,"iterations":1,"factCheck":{"mode":"On","scope":"Full","state":"Checked","open":[],"sourceConflicts":[],"corrected":[],"calls":1,"usedFallbackModel":false,"promptVersion":"fact-check-1"}}""";

    private const string ReviewWithoutLists =
        """{"schemaVersion":3,"kind":"direct","iterations":2,"review":{"versionsWritten":1,"deliveredVersion":1,"stop":"Clean","fullyChecked":true,"modelCalls":3,"inputChars":10}}""";

    [Theory]
    [InlineData(SchemaOne, false)]
    [InlineData(SchemaTwo, false)]
    [InlineData(null, false)]
    [InlineData(ReviewWithoutLists, true)]
    public async Task A_run_with_a_stored_report_of_any_schema_still_shows_its_result(string? stored, bool review)
    {
        await using var host = await AtelierEndToEndHost.StartAsync(postgres);
        var submission = await host.SubmitOrderAsync(new SubmitOrderRequest("Write a short note about the open room.", User, OrderEntry.Web, null));
        await host.WaitForOrderFinishedAsync(submission.OrderId);
        var run = await host.LatestRunAsync(submission.OrderId);
        await host.QueryAsync(db => db.Runs.Where(r => r.Id == run.Id).ExecuteUpdateAsync(s => s.SetProperty(r => r.ReportJson, stored)));

        var result = await host.ResultAsync(submission.OrderId, User);

        Assert.Equal(run.FinalText, result.Text);
        if (stored is null)
            Assert.Null(result.Checks);
        else
            Assert.NotNull(result.Checks);
        if (review)
            Assert.Contains("Version 1 of 1 was delivered.", result.Checks!.Checked);
        var answer = await host.CallMcpToolAsync("get_order_result", new { orderId = submission.OrderId.ToString() });
        Assert.False(string.IsNullOrWhiteSpace(run.FinalText));
        Assert.Equal(run.FinalText, answer.GetProperty("text").GetString());
    }
}
