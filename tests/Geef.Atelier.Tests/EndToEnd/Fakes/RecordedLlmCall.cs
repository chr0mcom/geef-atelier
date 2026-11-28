using System.Text;
using System.Text.Json;
using Geef.Atelier.Infrastructure.Llm;

namespace Geef.Atelier.Tests.EndToEnd.Fakes;

/// <summary>Role of an outgoing LLM call, derived from the request body.</summary>
internal enum LlmRole
{
    Executor,
    Reviewer,
    Refiner,
    QueryExtractor,
    Other,
    StrategyAdvisor,
    RequirementsReview,
    ReaderReview,
    IterationAdvisor,
    Fidelity,
    StyleEditor,
}

/// <summary>One chat message of a recorded LLM request.</summary>
internal sealed record RecordedMessage(string Role, string? Content);

/// <summary>
/// One recorded request to the OpenAI-compatible chat endpoint, as the Atelier sent it to the cli-proxy or to OpenRouter.
/// </summary>
internal sealed record RecordedLlmCall(
    int Index,
    string Method,
    string Url,
    string? Model,
    LlmRole Role,
    IReadOnlyList<RecordedMessage> Messages,
    bool DocumentMode,
    string? Document,
    string? ContextDocument,
    IReadOnlyList<string> ToolNames,
    string? ToolChoice,
    bool HasSynthesizeSchema,
    string RawBody)
{
    /// <summary>Name of the named HTTP client the request went through (<c>llm</c> or <c>llm-style</c>).</summary>
    public string ClientName { get; init; } = HttpClientNames.Llm;

    /// <summary>
    /// The request headers (names without regard to case, several values joined with a comma). The value of <c>Authorization</c> is
    /// replaced by <see cref="RedactedHeader"/> unless it carries the invented OpenRouter key of the end-to-end host, so that a real
    /// key of the machine never reaches an assertion message.
    /// </summary>
    public IReadOnlyDictionary<string, string> Headers { get; init; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    /// <summary>Value recorded instead of an <c>Authorization</c> header that is not the invented test key.</summary>
    public const string RedactedHeader = "(redacted)";

    /// <summary>The value of the request header <paramref name="name"/>, or <c>null</c>.</summary>
    public string? Header(string name) => Headers.TryGetValue(name, out var value) ? value : null;

    /// <summary>Name of the response schema of a structured-output request, or <c>null</c>.</summary>
    public string? SchemaName { get; init; }

    /// <summary>The parsed request body, to assert fields such as <c>provider</c>, <c>usage</c> or <c>reasoning_effort</c>.</summary>
    public JsonElement Body()
    {
        using var document = JsonDocument.Parse(RawBody);
        return document.RootElement.Clone();
    }

    /// <summary>
    /// True when any string anywhere in the request body or any header value contains <paramref name="text"/> (ordinal comparison,
    /// after JSON unescaping, so that umlauts and line breaks are found as the model reads them).
    /// </summary>
    public bool Carries(string text) =>
        Headers.Values.Any(v => v.Contains(text, StringComparison.Ordinal))
        || (RawBody.Length > 0 && Strings(Body()).Any(s => s.Contains(text, StringComparison.Ordinal)));

    private static IEnumerable<string> Strings(JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.String => [element.GetString()!],
        JsonValueKind.Array => element.EnumerateArray().SelectMany(Strings),
        JsonValueKind.Object => element.EnumerateObject().SelectMany(p => Strings(p.Value).Prepend(p.Name)),
        _ => [],
    };

    /// <summary>Content of the last user message, or an empty string.</summary>
    public string UserPrompt =>
        Messages.LastOrDefault(m => m.Role == "user")?.Content ?? string.Empty;

    /// <summary>Content of the first system message, or an empty string.</summary>
    public string SystemPrompt =>
        Messages.FirstOrDefault(m => m.Role == "system")?.Content ?? string.Empty;

    /// <summary>
    /// Everything the model would see: all message contents plus the document-mode fields
    /// (<c>draft.md</c> content and the <c>context.md</c> context document).
    /// </summary>
    public string PromptText
    {
        get
        {
            var sb = new StringBuilder();
            foreach (var message in Messages)
                sb.AppendLine(message.Content);
            if (Document is not null)
                sb.AppendLine(Document);
            if (ContextDocument is not null)
                sb.AppendLine(ContextDocument);
            return sb.ToString();
        }
    }
}
