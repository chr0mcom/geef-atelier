using Microsoft.Extensions.Hosting;

namespace Geef.Atelier.Infrastructure.Pipeline.Review.Style;

/// <summary>
/// Check at start: rejects an empty reasoning effort or <c>max</c>, and warns with the name of the missing variable when the style
/// edit is on and its provider has no key.
/// </summary>
internal sealed class StylePassStartupCheck : IHostedService
{
    /// <inheritdoc/>
    public Task StartAsync(CancellationToken cancellationToken) => throw new NotImplementedException();

    /// <inheritdoc/>
    public Task StopAsync(CancellationToken cancellationToken) => throw new NotImplementedException();
}
