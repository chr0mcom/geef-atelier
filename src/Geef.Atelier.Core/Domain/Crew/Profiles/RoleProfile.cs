namespace Geef.Atelier.Core.Domain.Crew.Profiles;

/// <summary>
/// A model role of a run that is neither the writer nor a reviewer of the snapshot: the advisors and the style editor. Its prompt is
/// injected at pipeline build time.
/// </summary>
/// <param name="Name">Unique kebab-case name, such as <c>strategy-advisor</c>.</param>
/// <param name="DisplayName">Human-readable name.</param>
/// <param name="Description">One- or two-sentence summary of the role.</param>
/// <param name="Provider">Provider name.</param>
/// <param name="Model">Model identifier.</param>
/// <param name="MaxTokens">Optional output limit.</param>
/// <param name="ModelSlot">Role in the model matrix, from which the model is assigned per run.</param>
public sealed record RoleProfile(
    string Name,
    string DisplayName,
    string Description,
    string Provider,
    string Model,
    int? MaxTokens,
    Models.ModelSlot ModelSlot);
