using Geef.Atelier.Core.Domain.Checks;

namespace Geef.Atelier.Infrastructure.Pipeline.Review.Style;

/// <summary>Edits the wording of the best version with the style editor model.</summary>
internal interface IStyleEditor
{
    /// <summary>
    /// One attempt on the best version of the ledger. Everything else it needs (rubric, open fact findings, earlier version, earlier
    /// attempts for the lines of a second attempt) comes from the ledger. Records the attempt with
    /// <see cref="IStyleLedger.RecordStyleAttempt"/> before returning it. Failures come back as
    /// <see cref="StyleAttempt.Outcome"/>, never as an exception; only the cancellation of <paramref name="ct"/> is thrown.
    /// </summary>
    Task<StyleAttempt> EditAsync(StyleEditInput input, CancellationToken ct);
}

/// <summary>
/// What the execution step hands to one style attempt: iteration and attempt number (1 or 2), the rules of the request, whether the
/// run changes an earlier version, and the text that was to be changed (<c>null</c> otherwise).
/// </summary>
internal sealed record StyleEditInput(int Iteration, int Attempt, OrderConstraints Constraints, bool Revision, string? Seed);
