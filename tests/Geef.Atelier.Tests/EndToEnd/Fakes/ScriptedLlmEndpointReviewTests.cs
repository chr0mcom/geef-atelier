using System.Text.Json;
using Geef.Atelier.Core.Domain.Review;
using Geef.Atelier.Core.Domain.Review.Style;
using Geef.Atelier.Infrastructure.Llm;

namespace Geef.Atelier.Tests.EndToEnd.Fakes;

/// <summary>
/// The scripted endpoint of the path with review rounds, asked over the real <see cref="OpenAiCompatibleClient"/> so that the
/// requests have the wire format of the application.
/// </summary>
public sealed class ScriptedLlmEndpointReviewTests
{
    private const string Request = "Write a short note for visitors of the harbour museum.\nMention where the guided tour starts and where tickets are sold.";

    private readonly LlmTrafficRecorder _recorder = new();
    private readonly ScriptedLlmEndpoint _script;

    public ScriptedLlmEndpointReviewTests() => _script = new ScriptedLlmEndpoint(_recorder);

    [Theory]
    [InlineData(ReviewToolNames.ReviewRubric, nameof(LlmRole.StrategyAdvisor), true)]
    [InlineData(ReviewToolNames.CheckRequirements, nameof(LlmRole.RequirementsReview), true)]
    [InlineData(ReviewToolNames.ReadAsRecipient, nameof(LlmRole.ReaderReview), false)]
    [InlineData(ReviewToolNames.PlanRevision, nameof(LlmRole.IterationAdvisor), false)]
    [InlineData(ReviewToolNames.CompareEdit, nameof(LlmRole.Fidelity), true)]
    public async Task A_role_is_recognised_by_its_schema_or_tool_name(string tool, string role, bool responseFormat)
    {
        var response = await AskAsync(tool, "<request>" + Request + "</request>", responseFormat);

        Assert.Equal(role, Assert.Single(_recorder.Calls).Role.ToString());
        using var json = JsonDocument.Parse(StructuredOutput.ExtractJson(response)!);
        Assert.Equal(JsonValueKind.Object, json.RootElement.ValueKind);
        Assert.Equal(!responseFormat, response.ToolName == tool);
    }

    [Fact]
    public async Task The_default_rubric_has_two_explicit_criteria_quoted_from_the_request()
    {
        var response = await AskAsync(ReviewToolNames.ReviewRubric, "<material>\n<request>" + Request + "</request>\n</material>");

        var rubric = JsonSerializer.Deserialize<ProposedRubric>(response.Text)!;
        Assert.Equal(2, rubric.Criteria.Count);
        Assert.All(rubric.Criteria, c => Assert.Equal("explicit", c.Kind));
        Assert.All(rubric.Criteria, c => Assert.Contains(c.Quote!, Request, StringComparison.Ordinal));
        Assert.NotEqual(rubric.Criteria[0].Quote, rubric.Criteria[1].Quote);
    }

    [Fact]
    public async Task The_default_rubric_of_a_change_quotes_the_change_and_keeps_the_rest()
    {
        var response = await AskAsync(ReviewToolNames.ReviewRubric,
            "<material>\n<request>" + Request + "</request>\n<change>Make the tone friendlier.</change>\n</material>");

        var rubric = JsonSerializer.Deserialize<ProposedRubric>(response.Text)!;
        Assert.All(rubric.Criteria, c => Assert.Equal("Make the tone friendlier.", c.Quote));
        Assert.Equal(ScriptedReviewDefaults.KeepTheRestRequirement, rubric.Criteria[1].Requirement);
    }

    [Fact]
    public async Task Version_one_violates_the_second_criterion_and_the_recheck_resolves_it()
    {
        const string criteria = "<criteria>\nC1 [asked for] First point — \"a\"\nC2 [asked for] Second point — \"b\"\nC3 [expected] Third point\n</criteria>\n";

        var first = await RequirementsAsync(criteria + "<text>\n" + ScriptedReviewDefaults.ReviewedDraft + "\n</text>");
        var recheck = await RequirementsAsync(criteria + "<earlier_findings>\nF3 Second point — missing: x\n</earlier_findings>\n" +
                                              "<changed_passages>\n[1] " + ScriptedReviewDefaults.RevisionSentence + "\n</changed_passages>\n" +
                                              "<text>\n" + ScriptedReviewDefaults.ReviewedDraft + "\n\n" + ScriptedReviewDefaults.RevisionSentence + "\n</text>");

        Assert.Equal(["met", "violated", "met"], first.Verdicts.Select(v => v.Verdict));
        Assert.False(string.IsNullOrWhiteSpace(first.Verdicts[1].Missing));
        Assert.All(first.Verdicts.Where(v => v.Verdict == "met"), v => Assert.Contains(v.EvidenceQuote!, ScriptedReviewDefaults.ReviewedDraft, StringComparison.Ordinal));
        Assert.Empty(first.Earlier);
        Assert.All(recheck.Verdicts, v => Assert.Equal("met", v.Verdict));
        Assert.All(recheck.Verdicts, v => Assert.Equal(ScriptedReviewDefaults.RevisionSentence, v.EvidenceQuote));
        Assert.Equal(("F3", "resolved"), (Assert.Single(recheck.Earlier).Id, recheck.Earlier[0].Status));
    }

    [Fact]
    public async Task The_default_plan_has_one_change_for_every_open_point()
    {
        var response = await AskAsync(ReviewToolNames.PlanRevision,
            "<review_points>\nF1 [blocking] [requirements] Missing point\nF2 [note] [reader] Late main point\nF3 [fixed] [checks] Too long\n</review_points>\n<draft>\nF9 is text\n</draft>");

        var plan = JsonSerializer.Deserialize<ProposedPlan>(response.Text)!;
        Assert.Equal(["F1", "F2"], Assert.Single(plan.Changes).Because);
        Assert.Empty(plan.Discard);
    }

    [Fact]
    public async Task The_default_reader_and_fidelity_report_nothing()
    {
        var reader = JsonSerializer.Deserialize<ReaderAnswer>((await AskAsync(ReviewToolNames.ReadAsRecipient, "<text>\nA.\n</text>")).Text)!;
        var fidelity = JsonSerializer.Deserialize<FidelityAnswer>((await AskAsync(ReviewToolNames.CompareEdit, "<original>\nA.\n</original>")).Text)!;

        Assert.Empty(reader.Findings);
        Assert.Equal("yes", reader.WouldAct);
        Assert.Empty(fidelity.Differences);
    }

    [Fact]
    public async Task The_writer_adds_one_sentence_per_revision_to_the_base_text()
    {
        var first = await WriteAsync("A copy edit follows that removes filler and stock phrases and makes the text shorter.", string.Empty);
        var revised = await WriteAsync("Your text is in draft.md. It was reviewed, and an editor decided what to change.", first);
        var again = await WriteAsync("Your revision is in draft.md. It fixed some things and broke others. Repair exactly these", revised);

        Assert.Equal(ScriptedReviewDefaults.ReviewedDraft, first);
        Assert.Equal(first + "\n\n" + ScriptedReviewDefaults.RevisionSentence, revised);
        Assert.StartsWith(revised + "\n\n", again, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_writer_of_the_direct_path_keeps_its_default_text() =>
        Assert.Equal(ScriptedLlmEndpoint.DefaultExecutorText, await WriteAsync("Write the complete text into draft.md now.", string.Empty));

    [Fact]
    public async Task The_default_style_edit_shortens_two_sentences_and_keeps_the_rest()
    {
        var original = ScriptedReviewDefaults.ReviewedDraft + "\n\n" + ScriptedReviewDefaults.RevisionSentence;

        var response = await AskStyleAsync("<textsorte>Informationstext</textsorte>\n<befund></befund>\n\n<text>\n" + original + "\n</text>");

        var call = Assert.Single(_recorder.CallsOn(HttpClientNames.LlmStyle));
        Assert.Equal(LlmRole.StyleEditor, call.Role);
        Assert.StartsWith("Einordnung: ", response.Text, StringComparison.Ordinal);
        var edited = response.Text[(response.Text.IndexOf("\n---\n", StringComparison.Ordinal) + 5)..];
        var before = original.Split(". ");
        var after = edited.Split(". ");
        Assert.Equal(before.Length, after.Length);
        Assert.Equal(2, before.Zip(after).Count(pair => pair.Second.Length < pair.First.Length));
        Assert.Contains("The guided tour begins at the old lighthouse gate.", edited, StringComparison.Ordinal);
        Assert.Contains("Our volunteers are happy to answer your questions.", edited, StringComparison.Ordinal);
        Assert.EndsWith(ScriptedReviewDefaults.RevisionSentence, edited, StringComparison.Ordinal);
    }

    [Fact]
    public void Any_text_with_two_longer_sentences_loses_something_in_two_of_them()
    {
        const string text = "# Title of the note\n\nWe open the gate at noon. Please bring the printed ticket with you.";

        Assert.Equal("# Title of the note\n\nWe open gate at noon. Please bring printed ticket with you.", ScriptedReviewDefaults.Shorten(text));
    }

    [Fact]
    public async Task Queued_answers_come_in_order_and_then_the_default_returns()
    {
        _script.Enqueue(ScriptedRole.Fidelity,
            ScriptedAnswer.Refusal("scripted refusal"), ScriptedAnswer.Content("not json"), ScriptedAnswer.Error(500, "boom"));

        var refusal = await AskAsync(ReviewToolNames.CompareEdit, "x");
        var garbage = await AskAsync(ReviewToolNames.CompareEdit, "x");
        var error = await Assert.ThrowsAsync<HttpRequestException>(() => AskAsync(ReviewToolNames.CompareEdit, "x"));
        var normal = await AskAsync(ReviewToolNames.CompareEdit, "x");

        Assert.Equal(string.Empty, refusal.Text);
        Assert.Equal("not json", garbage.Text);
        Assert.Equal("boom", error.ErrorCode());
        Assert.Equal(ScriptedReviewDefaults.FidelityJson, normal.Text);
    }

    [Fact]
    public async Task Payment_required_and_queue_timeout_arrive_as_the_services_send_them()
    {
        _script.Enqueue(ScriptedRole.StyleEditor, ScriptedAnswer.PaymentRequired());
        _script.Enqueue(ScriptedRole.RequirementsReview, ScriptedAnswer.QueueTimeout());

        var credit = await Assert.ThrowsAsync<HttpRequestException>(() => AskStyleAsync("<text>\nA.\n</text>"));
        var queue = await Assert.ThrowsAsync<HttpRequestException>(() => AskAsync(ReviewToolNames.CheckRequirements, "x", timeoutSeconds: 145));

        Assert.Equal(System.Net.HttpStatusCode.PaymentRequired, credit.StatusCode);
        Assert.Contains("(waiting for a free slot) timed out after the caller's limit of 145 s", queue.Message, StringComparison.Ordinal);
        Assert.Equal(LlmApiError.CliTimeoutCode, queue.ErrorCode());
    }

    [Fact]
    public async Task A_hanging_answer_waits_until_the_caller_gives_up()
    {
        _script.Enqueue(ScriptedRole.ReaderReview, ScriptedAnswer.Hang());
        using var limit = new CancellationTokenSource(TimeSpan.FromMilliseconds(200));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => AskAsync(ReviewToolNames.ReadAsRecipient, "x", ct: limit.Token));

        Assert.Single(_recorder.CallsFor(LlmRole.ReaderReview));
    }

    [Fact]
    public async Task A_responder_answers_when_the_queue_is_empty()
    {
        _script.SetResponder(ScriptedRole.Fidelity, call => call.Carries("trigger") ? ScriptedAnswer.Content("{}") : null);

        Assert.Equal("{}", (await AskAsync(ReviewToolNames.CompareEdit, "trigger")).Text);
        Assert.Equal(ScriptedReviewDefaults.FidelityJson, (await AskAsync(ReviewToolNames.CompareEdit, "x")).Text);
    }

    [Fact]
    public async Task Headers_and_body_are_recorded_and_foreign_keys_are_redacted()
    {
        await AskAsync(ReviewToolNames.CompareEdit, "Grüße\nzweite Zeile", timeoutSeconds: 85, apiKey: "some-other-key");
        await AskStyleAsync("<text>\nA.\n</text>");

        var gateway = _recorder.Calls[0];
        Assert.Equal("85", gateway.Header(OpenAiCompatibleClient.TimeoutHeader));
        Assert.Equal(OpenAiCompatibleClient.FailoverSameModel, gateway.Header(OpenAiCompatibleClient.FailoverHeader));
        Assert.Equal(RecordedLlmCall.RedactedHeader, gateway.Header("Authorization"));
        Assert.True(gateway.Carries("Grüße\nzweite Zeile"));
        Assert.Equal(ReviewToolNames.CompareEdit, gateway.SchemaName);
        Assert.Equal($"Bearer {ScriptedLlmEndpoint.OpenRouterKey}", _recorder.Calls[1].Header("Authorization"));
        Assert.Equal("moonshotai/kimi-k3.1-pro", _recorder.Calls[1].Body().GetProperty("model").GetString());
    }

    private async Task<RequirementsAnswer> RequirementsAsync(string prompt) =>
        JsonSerializer.Deserialize<RequirementsAnswer>((await AskAsync(ReviewToolNames.CheckRequirements, prompt)).Text)!;

    private Task<LlmResponse> AskAsync(string tool, string user, bool responseFormat = true, int? timeoutSeconds = null,
        string apiKey = ScriptedLlmEndpoint.OpenRouterKey, CancellationToken ct = default)
    {
        var (tools, choice, format) = StructuredOutput.Build(
            new LlmTool { Name = tool, Description = "d", InputSchema = JsonSerializer.SerializeToElement(new { type = "object" }) },
            responseFormat);
        var request = new LlmRequest
        {
            Model = "claude-sonnet-latest", SystemPrompt = "system", UserPrompt = user, Tools = tools, ToolChoice = choice,
            ResponseFormat = format, DisableFailover = true, ProxyTimeoutSeconds = timeoutSeconds,
        };
        return Client(_script.HandleAsync, "http://cli-proxy.e2e.invalid:8090/v1/claude", apiKey).CompleteAsync(request, ct);
    }

    private Task<LlmResponse> AskStyleAsync(string user) =>
        Client(_script.HandleStyleAsync, "https://openrouter.e2e.invalid/api/v1", ScriptedLlmEndpoint.OpenRouterKey).CompleteAsync(
            new LlmRequest { Model = "moonshotai/kimi-k3.1-pro", SystemPrompt = "system", UserPrompt = user }, CancellationToken.None);

    private async Task<string> WriteAsync(string user, string document) =>
        (await Client(_script.HandleAsync, "http://cli-proxy.e2e.invalid:8090/v1/claude", "k").CompleteAsync(
            new LlmRequest
            {
                Model = "claude-opus-latest", SystemPrompt = "system", UserPrompt = user, DocumentMode = true, Document = document,
            }, CancellationToken.None)).Text;

    private static OpenAiCompatibleClient Client(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> handler, string endpoint, string apiKey) =>
        new(new HttpClient(new StubHttpMessageHandler(handler)), endpoint, apiKey);
}
