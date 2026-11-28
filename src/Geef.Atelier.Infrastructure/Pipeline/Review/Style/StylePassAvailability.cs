using Geef.Atelier.Application.Providers;
using Geef.Atelier.Application.Security;
using Geef.Atelier.Core.Configuration;
using Geef.Atelier.Core.Domain.Crew.Models;
using Geef.Atelier.Core.Domain.Providers;
using Geef.Atelier.Core.Domain.Review.Style;
using Geef.Atelier.Infrastructure.Llm;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Geef.Atelier.Infrastructure.Pipeline.Review.Style;

/// <summary>
/// <see cref="IStylePassAvailability"/> from the options and whether the provider of the style editor has a key. The key is looked
/// for where <see cref="LlmClientResolver"/> takes it from: the environment variable the provider names, otherwise the configured
/// fallback of the provider.
/// </summary>
internal sealed class StylePassAvailability(
    IOptions<StylePassOptions> options,
    IServiceScopeFactory scopes,
    IOptions<LlmOptions> llm,
    IEnvReferencePolicy? envReferencePolicy = null) : IStylePassAvailability
{
    private readonly IEnvReferencePolicy _envPolicy = envReferencePolicy ?? EnvReferencePolicy.Default;

    /// <inheritdoc/>
    public string? UnavailableReason =>
        options.Value.Mode == StylePassMode.Off ? StylePassReasons.SwitchedOff
        : HasKeyAsync(CancellationToken.None).GetAwaiter().GetResult() ? null
        : StylePassReasons.NotConfigured;

    /// <inheritdoc/>
    public async Task<bool> CanRunAsync(CancellationToken ct = default) =>
        options.Value.Mode != StylePassMode.Off && await HasKeyAsync(ct);

    private async Task<bool> HasKeyAsync(CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var provider = await scope.ServiceProvider.GetRequiredService<IProviderService>()
            .GetByNameAsync(ModelMatrix.OpenRouter, ct).ConfigureAwait(false);

        if (provider is { Type: ProviderType.Http })
        {
            var variable = HttpProviderSettings.FromSettings(provider.Settings).ApiKeyEnv;
            return variable is not { Length: > 0 }
                || !string.IsNullOrWhiteSpace(_envPolicy.Read(variable, $"provider '{ModelMatrix.OpenRouter}' API key"));
        }

        return llm.Value.ProvidersFallback.TryGetValue(ModelMatrix.OpenRouter, out var fallback)
            && !string.IsNullOrWhiteSpace(fallback.ApiKey);
    }
}
