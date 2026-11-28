#pragma warning disable CS9113
using Geef.Atelier.Core.Configuration;
using Microsoft.Extensions.Options;

namespace Geef.Atelier.Infrastructure.Pipeline.Review;

/// <summary>Singleton <see cref="IModelCallGate"/> with one semaphore per provider of <see cref="ReviewOptions.MaxConcurrentCalls"/>.</summary>
internal sealed class ModelCallGate(IOptions<ReviewOptions> options) : IModelCallGate
{
    /// <inheritdoc/>
    public Task<IDisposable?> EnterAsync(string provider, TimeSpan maxWait, CancellationToken ct) => throw new NotImplementedException();
}
