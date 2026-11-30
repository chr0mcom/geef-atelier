namespace Geef.Atelier.Core.Domain.Intake;

/// <summary>
/// Row of the table <c>OrderIntakeShadows</c>, which the shadow mode of the intake used (removed in D-096). Nothing writes or reads
/// the table any more; the entity stays only so that the model matches the baseline migration until a later migration drops the table.
/// </summary>
public sealed record OrderIntakeShadowEntity
{
    public required Guid OrderId { get; init; }

    /// <summary>Pending, Done, Failed, TimedOut or SkippedCap.</summary>
    public required string Status { get; init; }

    public int Attempts { get; init; }
    public DateTimeOffset? ClaimedAt { get; init; }

    /// <summary>Duration of the clarifier call alone.</summary>
    public int? DurationMs { get; init; }

    /// <summary>Number of questions after <see cref="QuestionGate"/>.</summary>
    public int? QuestionCount { get; init; }

    /// <summary>The complete <see cref="IntakeRecord"/> as JSON.</summary>
    public string? RecordJson { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset? CompletedAt { get; init; }
}
