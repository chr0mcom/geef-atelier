using System.Collections.Concurrent;
using Geef.Atelier.Core.Configuration;
using Microsoft.Extensions.Options;

namespace Geef.Atelier.Infrastructure.Pipeline.Review;

/// <summary>Singleton <see cref="IModelCallGate"/> with one semaphore per provider of <see cref="ReviewOptions.MaxConcurrentCalls"/>.</summary>
internal sealed class ModelCallGate(IOptions<ReviewOptions> options) : IModelCallGate
{
    private static readonly TimeSpan LongestWait = TimeSpan.FromMilliseconds(int.MaxValue - 1);

    private readonly ConcurrentDictionary<string, SemaphoreSlim> _gates = new(StringComparer.OrdinalIgnoreCase);

    /// <inheritdoc/>
    public async Task<IDisposable?> EnterAsync(string provider, TimeSpan maxWait, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (!options.Value.MaxConcurrentCalls.TryGetValue(provider, out var limit) || limit <= 0)
            return new Lease(null);

        var gate = _gates.GetOrAdd(provider, _ => new SemaphoreSlim(limit, limit));
        var wait = maxWait < TimeSpan.Zero ? TimeSpan.Zero : maxWait > LongestWait ? LongestWait : maxWait;
        return await gate.WaitAsync(wait, ct) ? new Lease(gate) : null;
    }

    private sealed class Lease(SemaphoreSlim? gate) : IDisposable
    {
        private SemaphoreSlim? _gate = gate;

        public void Dispose() => Interlocked.Exchange(ref _gate, null)?.Release();
    }
}
