using Geef.Atelier.Application.Runs;
using Geef.Atelier.Core.Domain.Review.Style;

namespace Geef.Atelier.Infrastructure.Pipeline.Review;

/// <summary>Whether runs end with the style edit.</summary>
internal interface IStylePassAvailability : IFinalEditAvailability
{
    /// <summary>
    /// <c>null</c> when the style edit can run, otherwise <see cref="StylePassReasons.SwitchedOff"/> or
    /// <see cref="StylePassReasons.NotConfigured"/>.
    /// </summary>
    string? UnavailableReason { get; }
}
