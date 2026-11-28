namespace Geef.Atelier.Infrastructure.Pipeline.Review.Style;

/// <summary><see cref="IStylePassAvailability"/> from the options and whether the provider of the style editor has a key.</summary>
internal sealed class StylePassAvailability : IStylePassAvailability
{
    /// <inheritdoc/>
    public string? UnavailableReason => throw new NotImplementedException();
}
