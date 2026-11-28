namespace Geef.Atelier.Core.Domain;

/// <summary>Snapshot of the generated artifact text after each pipeline iteration.</summary>
public sealed class IterationEntity
{
    public required Guid Id { get; init; }
    public required Guid RunId { get; init; }
    public required int IterationNumber { get; init; }
    public required string ArtifactText { get; init; }
    public required DateTimeOffset CreatedAt { get; init; }

    /// <summary>
    /// What the iteration of a run with review rounds does: the name of a <see cref="Review.RoundKind"/> value; <c>null</c> on the
    /// direct path and for runs stored before review rounds existed.
    /// </summary>
    public string? Kind { get; init; }

    /// <summary>
    /// How the round of this iteration was closed (<see cref="Review.IterationDecisionCodes"/>); <c>null</c> while it is open and for
    /// runs without review rounds.
    /// </summary>
    public string? Decision { get; set; }

    // Cost tracking — null while the pass is running and when tracking is disabled.
    public int? ExecutorInputTokens { get; set; }
    public int? ExecutorOutputTokens { get; set; }
    public decimal? ExecutorCostEur { get; set; }
    public decimal? ReviewersTotalCostEur { get; set; }

    /// <summary>Cost of the advisors consulted for this iteration; <c>null</c> when none had a known cost.</summary>
    public decimal? AdvisorsCostEur { get; set; }

    public ICollection<IterationActorCostEntity> ActorCosts { get; set; } = new List<IterationActorCostEntity>();
}
