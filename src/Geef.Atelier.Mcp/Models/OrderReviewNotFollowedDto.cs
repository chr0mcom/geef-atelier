namespace Geef.Atelier.Mcp.Models;

/// <summary>A suggestion that was not followed: why in a few fixed words, and what was said about it.</summary>
public sealed record OrderReviewNotFollowedDto(string Problem, string Why, string? Reason = null);
