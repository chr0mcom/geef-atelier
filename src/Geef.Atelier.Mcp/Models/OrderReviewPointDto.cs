namespace Geef.Atelier.Mcp.Models;

/// <summary>A point a check raised: <paramref name="Check"/> names the check, <paramref name="Excerpt"/> the passage it is about.</summary>
public sealed record OrderReviewPointDto(string Check, string Problem, string? Excerpt = null, string? Missing = null);
