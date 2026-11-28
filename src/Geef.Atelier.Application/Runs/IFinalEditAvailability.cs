namespace Geef.Atelier.Application.Runs;

/// <summary>Whether the final style edit can run on this server now: it is switched on and its service is set up.</summary>
public interface IFinalEditAvailability
{
    /// <summary>True when a run can end with the final style edit, so that catching it up can succeed.</summary>
    Task<bool> CanRunAsync(CancellationToken ct = default);
}
