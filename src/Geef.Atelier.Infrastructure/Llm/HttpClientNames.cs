namespace Geef.Atelier.Infrastructure.Llm;

internal static class HttpClientNames
{
    internal const string Llm = "llm";

    /// <summary>
    /// Client of the final style edit, deliberately without a resilience handler: a call is never repeated automatically, because
    /// the style round decides about its one second attempt itself.
    /// </summary>
    internal const string LlmStyle = "llm-style";

    /// <summary>
    /// Short-timeout client for cli-proxy model lookups, deliberately without a resilience handler:
    /// retries and the shared circuit breaker of the "llm" client belong to real completions, and a
    /// failing model lookup must never open that breaker for them.
    /// </summary>
    internal const string CliProxyModels = "cli-proxy-models";
}
