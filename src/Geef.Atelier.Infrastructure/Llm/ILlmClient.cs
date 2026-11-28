using System.Text.Json;

namespace Geef.Atelier.Infrastructure.Llm;

public interface ILlmClient
{
    Task<LlmResponse> CompleteAsync(LlmRequest request, CancellationToken cancellationToken);
}

public sealed record LlmRequest
{
    public required string Model { get; init; }
    public required string SystemPrompt { get; init; }
    public required string UserPrompt { get; init; }
    public int MaxTokens { get; init; } = 16384;
    public IReadOnlyList<LlmTool>? Tools { get; init; }

    /// <summary>
    /// Null = no tool_choice. "function:&lt;name&gt;" = force specific tool. "auto" = model decides.
    /// </summary>
    public string? ToolChoice { get; init; }

    /// <summary>
    /// Optional OpenAI response_format for structured outputs. The CLI proxy constrains the model
    /// to JSON and validates it server-side (json_schema is validated against the supplied schema).
    /// Null = free-form text. Mutually meaningful with <see cref="Tools"/> but takes precedence on the proxy.
    /// </summary>
    public LlmResponseFormat? ResponseFormat { get; init; }

    /// <summary>
    /// When true, the CLI proxy writes the document to draft.md in an ephemeral workspace and
    /// runs the CLI agent in file-edit mode instead of text-completion mode. Only set for
    /// CLI-provider executor calls (claude-cli, codex-cli). API providers ignore these fields.
    /// </summary>
    public bool DocumentMode { get; init; }

    /// <summary>
    /// The current document content to place in draft.md before the CLI runs.
    /// Empty string on iteration 1 (no prior draft). Only meaningful when DocumentMode=true.
    /// </summary>
    public string? Document { get; init; }

    /// <summary>
    /// Large, static background context (web-research grounding + advisor consultations) kept
    /// separate from the steering instruction. In document mode the proxy materialises this as
    /// context.md in the workspace when it exceeds a size threshold (and references it from the
    /// prompt), otherwise it is prepended inline. Keeping it out of the argv prompt avoids the
    /// per-argument OS limit (MAX_ARG_STRLEN, 128 KB). Only meaningful when DocumentMode=true.
    /// </summary>
    public string? ContextDocument { get; init; }

    /// <summary>
    /// When true, the cli-proxy is asked to keep this call on the requested CLI and model (request header
    /// <c>x-cli-proxy-failover: same-model</c>): it may move to another account of the same CLI, which runs the same model under
    /// the same name, but never to another CLI. Used by callers whose result is only usable from the requested model, such as
    /// the direct-path writer in document mode. Other providers ignore it.
    /// </summary>
    public bool DisableFailover { get; init; }

    /// <summary>
    /// Optional reasoning effort sent as <c>reasoning_effort</c> (for example <c>low</c>); the cli-proxy passes it on to the
    /// CLI. Null or blank = the field is not sent, so the request stays exactly as before.
    /// </summary>
    public string? ReasoningEffort { get; init; }

    /// <summary>
    /// Optional time limit in whole seconds for the CLI process behind the cli-proxy (request header
    /// <c>x-cli-proxy-timeout-seconds</c>). The proxy ends the process and its child processes when it runs out and answers
    /// HTTP 504 <c>cli_timeout</c>. Null = no header, so the request stays exactly as before. Other providers ignore it.
    /// </summary>
    public int? ProxyTimeoutSeconds { get; init; }

    /// <summary>OpenRouter routing preferences, sent as <c>provider</c>. Null = the field is not sent.</summary>
    public LlmProviderPreferences? ProviderPreferences { get; init; }

    /// <summary>When true, <c>usage: { include: true }</c> is sent so that the answer reports its cost. False = the field is not sent.</summary>
    public bool IncludeUsage { get; init; }
}

/// <summary>Which upstream providers of OpenRouter may serve a request.</summary>
/// <param name="Only">Providers the request is limited to (<c>only</c>).</param>
/// <param name="AllowFallbacks">Value of <c>allow_fallbacks</c>.</param>
/// <param name="Zdr">Value of <c>zdr</c> (zero data retention required).</param>
/// <param name="DataCollection">Value of <c>data_collection</c>, such as <c>deny</c>; null = not sent.</param>
public sealed record LlmProviderPreferences(IReadOnlyList<string> Only, bool AllowFallbacks, bool Zdr, string? DataCollection);

/// <summary>
/// OpenAI response_format for structured outputs.
/// Type is "json_object" (any valid JSON object) or "json_schema" (validated against <see cref="Schema"/>).
/// </summary>
public sealed record LlmResponseFormat
{
    public required string Type { get; init; }       // "json_object" | "json_schema"
    public string? SchemaName { get; init; }         // logical name for json_schema
    public JsonElement? Schema { get; init; }        // JSON Schema; required for json_schema
    public bool Strict { get; init; } = true;

    public static LlmResponseFormat JsonSchema(string name, JsonElement schema, bool strict = true)
        => new() { Type = "json_schema", SchemaName = name, Schema = schema, Strict = strict };
}

public sealed record LlmResponse
{
    public required string Text { get; init; }

    /// <summary>Name of the tool called; null when finish_reason != "tool_calls".</summary>
    public string? ToolName { get; init; }

    /// <summary>Raw JSON string of the tool arguments; null when no tool was called.</summary>
    public string? ToolArgumentsJson { get; init; }

    public required LlmTokenUsage TokenUsage { get; init; }
    public required string FinishReason { get; init; }

    /// <summary>The <c>refusal</c> of the message, if the provider refused or the gateway rejected the structured answer.</summary>
    public string? Refusal { get; init; }

    /// <summary>Upstream provider that answered, as OpenRouter reports it (<c>provider</c>); null when not reported.</summary>
    public string? Provider { get; init; }

    /// <summary>Cost of the call in US dollars as reported in <c>usage.cost</c>; null when not reported.</summary>
    public decimal? CostUsd { get; init; }
}

public sealed record LlmTokenUsage
{
    public required int InputTokens { get; init; }
    public required int OutputTokens { get; init; }

    /// <summary>Subset of <see cref="InputTokens"/> served from prompt cache (cheaper). Null = not reported.</summary>
    public int? CachedInputTokens { get; init; }

    /// <summary>Subset of <see cref="OutputTokens"/> spent on reasoning. Null = not reported.</summary>
    public int? ReasoningTokens { get; init; }
}

public sealed record LlmTool
{
    public required string Name { get; init; }
    public required string Description { get; init; }

    /// <summary>JSON Schema as a <see cref="JsonElement"/> — serialized verbatim into the tools array.</summary>
    public required JsonElement InputSchema { get; init; }
}
