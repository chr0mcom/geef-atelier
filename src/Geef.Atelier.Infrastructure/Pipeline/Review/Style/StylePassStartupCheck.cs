using Geef.Atelier.Core.Configuration;
using Geef.Atelier.Core.Domain.Providers;
using Geef.Atelier.Core.Domain.Review.Style;
using Geef.Atelier.Core.Domain.Warnings;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Geef.Atelier.Infrastructure.Pipeline.Review.Style;

/// <summary>
/// Check at start: rejects an empty reasoning effort or <c>max</c>, and warns with the name of the missing variable when the style
/// edit is on and its provider has no key.
/// </summary>
internal sealed class StylePassStartupCheck(
    IOptions<StylePassOptions> options,
    IStylePassAvailability availability,
    ILogger<StylePassStartupCheck> logger) : IHostedService
{
    /// <summary>The environment variable of the key of the provider of the style editor.</summary>
    internal static string KeyVariable { get; } =
        HttpProviderSettings.FromSettings(SystemProviders.OpenRouter.Settings).ApiKeyEnv!;

    /// <summary>Whether <paramref name="effort"/> may be sent: not empty and never <c>max</c>.</summary>
    public static bool IsAllowedEffort(string? effort) =>
        !string.IsNullOrWhiteSpace(effort) && !string.Equals(effort.Trim(), "max", StringComparison.OrdinalIgnoreCase);

    /// <inheritdoc/>
    public Task StartAsync(CancellationToken cancellationToken)
    {
        if (!IsAllowedEffort(options.Value.ReasoningEffort))
            throw new InvalidOperationException(
                $"{StylePassOptions.SectionName}:{nameof(StylePassOptions.ReasoningEffort)} must be a reasoning effort such as 'high'; " +
                "it must not be empty or 'max'.");

        try
        {
            if (availability.UnavailableReason == StylePassReasons.NotConfigured)
                logger.LogWarning("The final style edit is switched on but not set up: {Variable} is not set, so runs end without it.",
                    KeyVariable);
        }
        catch (Exception ex)
        {
            logger.LogWarning("Whether the final style edit is set up could not be checked at start: {Error}", ex.ToRedactedLogText());
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
