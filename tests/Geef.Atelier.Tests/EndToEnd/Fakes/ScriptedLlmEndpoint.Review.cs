using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Geef.Atelier.Core.Domain.Review;
using Geef.Atelier.Infrastructure.Llm;

namespace Geef.Atelier.Tests.EndToEnd.Fakes;

/// <summary>A role the scripted endpoint keeps a queue of answers for.</summary>
internal enum ScriptedRole
{
    /// <summary>The writer (the same queue as <see cref="ScriptedLlmEndpoint.EnqueueExecutorText"/>).</summary>
    Writer,

    /// <summary>The fact check (<c>check_facts</c>).</summary>
    FactCheck,

    /// <summary>The strategy advisor (<c>review_rubric</c>).</summary>
    StrategyAdvisor,

    /// <summary>The requirements review (<c>check_requirements</c>).</summary>
    RequirementsReview,

    /// <summary>The critical first reader (<c>read_as_recipient</c>).</summary>
    ReaderReview,

    /// <summary>The iteration advisor (<c>plan_revision</c>).</summary>
    IterationAdvisor,

    /// <summary>The fidelity comparison (<c>compare_edit</c>).</summary>
    Fidelity,

    /// <summary>The style edit (its model on the <c>llm-style</c> client).</summary>
    StyleEditor,
}

/// <summary>What a queued answer does.</summary>
internal enum ScriptedAnswerKind
{
    Content,
    Error,
    Hang,
    Refusal,
    PaymentRequired,
    QueueTimeout,
}

/// <summary>One queued answer of a role.</summary>
internal sealed record ScriptedAnswer(ScriptedAnswerKind Kind, string? Text = null, int Status = 200, string? Code = null)
{
    /// <summary>
    /// The answer of the model, word for word: the JSON of a structured role (valid or not), the text of the writer, or the whole
    /// answer of the style editor (see <see cref="ScriptedReviewDefaults.StyleResponse"/>).
    /// </summary>
    public static ScriptedAnswer Content(string text) => new(ScriptedAnswerKind.Content, text);

    /// <summary>
    /// An HTTP error with <paramref name="code"/> in the error envelope, without <c>Retry-After</c>; the writer alone gets the
    /// cli-proxy envelope that adds <c>Retry-After</c> to a 503.
    /// </summary>
    public static ScriptedAnswer Error(int status, string code = "scripted") => new(ScriptedAnswerKind.Error, Status: status, Code: code);

    /// <summary>No answer at all: the call waits until the caller gives up (its own time limit).</summary>
    public static ScriptedAnswer Hang() => new(ScriptedAnswerKind.Hang);

    /// <summary>HTTP 200 with <c>content = null</c> and a <c>refusal</c>, as the cli-proxy rejects a structured answer.</summary>
    public static ScriptedAnswer Refusal(string refusal = "Could not produce valid structured output: scripted") =>
        new(ScriptedAnswerKind.Refusal, refusal);

    /// <summary>HTTP 402 as OpenRouter sends it when the credit does not cover the requests in flight.</summary>
    public static ScriptedAnswer PaymentRequired() => new(ScriptedAnswerKind.PaymentRequired, Status: 402);

    /// <summary>
    /// The cli-proxy's answer when the caller's time limit ran out while the call waited for a free CLI slot: HTTP 504
    /// <c>cli_timeout</c> with "(waiting for a free slot)" in the message.
    /// </summary>
    public static ScriptedAnswer QueueTimeout() => new(ScriptedAnswerKind.QueueTimeout, Status: 504, Code: "cli_timeout");
}

internal sealed partial class ScriptedLlmEndpoint
{
    /// <summary>The invented OpenRouter key of the end-to-end host; the only <c>Authorization</c> value that is recorded as sent.</summary>
    public const string OpenRouterKey = "e2e-openrouter-key";

    private readonly ConcurrentDictionary<ScriptedRole, ConcurrentQueue<ScriptedAnswer>> _answers = new();
    private readonly ConcurrentDictionary<ScriptedRole, Func<RecordedLlmCall, ScriptedAnswer?>> _responders = new();

    /// <summary>Upstream provider the answers of the style editor name.</summary>
    public string StyleProvider { get; set; } = "Fireworks";

    /// <summary>Cost in US dollars the answers of the style editor report in <c>usage.cost</c>.</summary>
    public decimal StyleCostUsd { get; set; } = 0.0123m;

    /// <summary>Queues answers of <paramref name="role"/>; once its queue is empty the responder or the default answers.</summary>
    public void Enqueue(ScriptedRole role, params ScriptedAnswer[] answers)
    {
        var queue = _answers.GetOrAdd(role, _ => new ConcurrentQueue<ScriptedAnswer>());
        foreach (var answer in answers)
            queue.Enqueue(answer);
    }

    /// <summary>
    /// Answers every call of <paramref name="role"/> whose queue is empty from the recorded request, for scripts that depend on the
    /// content or hold for all calls; a <c>null</c> result keeps the default answer.
    /// </summary>
    public void SetResponder(ScriptedRole role, Func<RecordedLlmCall, ScriptedAnswer?> responder) => _responders[role] = responder;

    /// <summary>Handles one HTTP request sent through the named <c>llm-style</c> client, which only the style editor uses.</summary>
    public async Task<HttpResponseMessage> HandleStyleAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var url = request.RequestUri?.ToString() ?? string.Empty;
        var body = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
        var call = Record(request, url, body, HttpClientNames.LlmStyle);

        return call.Role == LlmRole.StyleEditor
            ? await RoleAsync(ScriptedRole.StyleEditor, call, cancellationToken)
            : PlainError(400, "unexpected_request_on_llm_style");
    }

    private RecordedLlmCall Record(HttpRequestMessage request, string url, string body, string clientName)
    {
        var headers = request.Headers.ToDictionary(
            h => h.Key,
            h => h.Key.Equals("Authorization", StringComparison.OrdinalIgnoreCase) && string.Join(",", h.Value) != $"Bearer {OpenRouterKey}"
                ? RecordedLlmCall.RedactedHeader
                : string.Join(",", h.Value),
            StringComparer.OrdinalIgnoreCase);
        var call = Parse(recorder.NextIndex(), request.Method.Method, url, body, clientName) with { Headers = headers };
        recorder.Add(call);
        return call;
    }

    private static LlmRole? ClassifyReviewRole(string? schemaName, IReadOnlyList<string> toolNames)
    {
        foreach (var name in schemaName is null ? toolNames : [schemaName, .. toolNames])
        {
            switch (name)
            {
                case ReviewToolNames.ReviewRubric: return LlmRole.StrategyAdvisor;
                case ReviewToolNames.CheckRequirements: return LlmRole.RequirementsReview;
                case ReviewToolNames.ReadAsRecipient: return LlmRole.ReaderReview;
                case ReviewToolNames.PlanRevision: return LlmRole.IterationAdvisor;
                case ReviewToolNames.CompareEdit: return LlmRole.Fidelity;
            }
        }
        return null;
    }

    private static ScriptedRole? ReviewRoleOf(LlmRole role) => role switch
    {
        LlmRole.StrategyAdvisor => ScriptedRole.StrategyAdvisor,
        LlmRole.RequirementsReview => ScriptedRole.RequirementsReview,
        LlmRole.ReaderReview => ScriptedRole.ReaderReview,
        LlmRole.IterationAdvisor => ScriptedRole.IterationAdvisor,
        LlmRole.Fidelity => ScriptedRole.Fidelity,
        _ => null,
    };

    private async Task<HttpResponseMessage> RoleAsync(ScriptedRole role, RecordedLlmCall call, CancellationToken cancellationToken)
    {
        var answer = _answers.TryGetValue(role, out var queue) && queue.TryDequeue(out var queued)
            ? queued
            : (_responders.TryGetValue(role, out var responder) ? responder(call) : null) ?? ScriptedAnswer.Content(DefaultText(role, call));

        switch (answer.Kind)
        {
            case ScriptedAnswerKind.Content:
                return Json(ContentEnvelope(role, call, answer.Text!));
            case ScriptedAnswerKind.Refusal:
                return Json(Envelope(call, new JsonObject { ["role"] = "assistant", ["content"] = null, ["refusal"] = answer.Text }, "stop"));
            case ScriptedAnswerKind.Hang:
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
                throw new OperationCanceledException(cancellationToken);
            case ScriptedAnswerKind.PaymentRequired:
                return PaymentRequiredError();
            case ScriptedAnswerKind.QueueTimeout:
                return QueueTimeoutError(call);
            default:
                return role == ScriptedRole.Writer ? ErrorEnvelope(answer.Status, answer.Code!) : PlainError(answer.Status, answer.Code!);
        }
    }

    private string DefaultText(ScriptedRole role, RecordedLlmCall call) => role switch
    {
        ScriptedRole.Writer => ScriptedReviewDefaults.Writer(call, ExecutorText),
        ScriptedRole.FactCheck => DefaultFactCheckJson,
        ScriptedRole.StrategyAdvisor => ScriptedReviewDefaults.Rubric(call.UserPrompt),
        ScriptedRole.RequirementsReview => ScriptedReviewDefaults.Requirements(call.UserPrompt),
        ScriptedRole.ReaderReview => ScriptedReviewDefaults.Reader(call.UserPrompt),
        ScriptedRole.IterationAdvisor => ScriptedReviewDefaults.Plan(call.UserPrompt),
        ScriptedRole.Fidelity => ScriptedReviewDefaults.FidelityJson,
        ScriptedRole.StyleEditor => ScriptedReviewDefaults.Style(call.UserPrompt),
        _ => throw new ArgumentOutOfRangeException(nameof(role), role, "Unknown scripted role."),
    };

    private JsonObject ContentEnvelope(ScriptedRole role, RecordedLlmCall call, string content)
    {
        if (role != ScriptedRole.Writer && call.SchemaName is null
            && call.ToolChoice is { } choice && choice.StartsWith("function:", StringComparison.Ordinal))
            return ToolCallResponse(call, choice["function:".Length..], content);

        var envelope = Envelope(call, new JsonObject { ["role"] = "assistant", ["content"] = content }, "stop",
            role == ScriptedRole.Writer ? ExecutorPromptTokens : null);
        if (role == ScriptedRole.StyleEditor)
        {
            envelope["provider"] = StyleProvider;
            envelope["usage"]!["cost"] = StyleCostUsd;
        }
        return envelope;
    }

    private static HttpResponseMessage PaymentRequiredError()
    {
        var payload = new JsonObject
        {
            ["error"] = new JsonObject
            {
                ["message"] = "This request would exceed your available credits given your current in-flight requests. Retry after in-flight requests settle, or add credits.",
                ["code"] = 402,
                ["metadata"] = new JsonObject { ["reason"] = "in_flight_budget_exhausted" },
            },
        };
        return new HttpResponseMessage(HttpStatusCode.PaymentRequired)
        {
            Content = new StringContent(payload.ToJsonString(), Encoding.UTF8, "application/json"),
        };
    }

    private static HttpResponseMessage QueueTimeoutError(RecordedLlmCall call)
    {
        var cli = call.Url.Contains("/codex", StringComparison.Ordinal) ? "codex" : "claude";
        var seconds = call.Header(OpenAiCompatibleClient.TimeoutHeader) ?? "0";
        var payload = new JsonObject
        {
            ["error"] = new JsonObject
            {
                ["message"] = $"{cli} CLI (waiting for a free slot) timed out after the caller's limit of {seconds} s",
                ["type"] = "api_error",
                ["code"] = "cli_timeout",
                ["param"] = null,
            },
        };
        return new HttpResponseMessage(HttpStatusCode.GatewayTimeout)
        {
            Content = new StringContent(payload.ToJsonString(), Encoding.UTF8, "application/json"),
        };
    }
}
