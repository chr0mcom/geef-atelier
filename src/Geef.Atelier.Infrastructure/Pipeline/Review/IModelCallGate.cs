namespace Geef.Atelier.Infrastructure.Pipeline.Review;

/// <summary>Limits the concurrent model calls per provider across the whole process.</summary>
internal interface IModelCallGate
{
    /// <summary>
    /// Waits at most <paramref name="maxWait"/> for a slot of <paramref name="provider"/>. The result releases the slot when it is
    /// disposed; <c>null</c> means that none became free in time. A provider without a configured limit never waits. The time limit
    /// of the call starts after this returned.
    /// </summary>
    Task<IDisposable?> EnterAsync(string provider, TimeSpan maxWait, CancellationToken ct);
}
