using Geef.Atelier.Core.Domain.Review.Style;

namespace Geef.Atelier.Infrastructure.Pipeline.Review;

/// <summary>How the calls of one style attempt ended.</summary>
internal enum StyleCallOutcome
{
    /// <summary>A readable answer for the text; single pieces may be left unedited (<see cref="StyleAttempt.PiecesNotEdited"/>).</summary>
    Answered = 0,

    /// <summary>No usable answer: time limit of a call, HTTP error, no matching provider or an unreadable answer.</summary>
    ServiceFailed = 1,

    /// <summary>HTTP 402.</summary>
    NoCredit = 2,

    /// <summary>The style time limit did not allow any call.</summary>
    OutOfTime = 3,
}

/// <summary>
/// One attempt of the style edit, which is one iteration of the run. <see cref="Number"/> is 1 or 2. <see cref="Original"/> is the
/// text of the best version, <see cref="Edited"/> the complete answer put together (<c>null</c> unless
/// <see cref="Outcome"/> is <see cref="StyleCallOutcome.Answered"/>); <see cref="OriginalPieces"/> and <see cref="EditedPieces"/>
/// have the same number of entries when answered, and <see cref="EditedPieces"/> is empty otherwise.
/// <see cref="PiecesNotEdited"/> counts pieces kept as they were because no time was left. <see cref="Constraints"/> are those of the
/// whole text, <see cref="AuflagenKinds"/> the kinds of condition lines sent (<see cref="StyleAuflagenKinds"/>).
/// <see cref="CostUsd"/> is the sum over the calls as the service reported it, <c>null</c> when it reported none.
/// </summary>
internal sealed record StyleAttempt(int Iteration, int Number, StyleCallOutcome Outcome, string Original,
    IReadOnlyList<string> OriginalPieces, IReadOnlyList<string> EditedPieces, string? Edited, int PiecesNotEdited,
    StyleConstraints Constraints, IReadOnlyList<string> AuflagenKinds, string? Classification, string Model, string? Provider,
    decimal? CostUsd, int Calls);

/// <summary>What the checks without a model found: the sections of the attempt and their violations.</summary>
internal sealed record StyleGuardResult(IReadOnlyList<StyleSection> Sections, IReadOnlyList<StyleViolation> Violations);

/// <summary>
/// What the fidelity comparison found. <see cref="Failed"/> means that neither the model nor its substitute answered; then the other
/// fields are empty. <see cref="Unverifiable"/> counts the dropped reports whose difference could not be checked.
/// </summary>
internal sealed record FidelityResult(bool Failed, IReadOnlyList<StyleViolation> Violations, IReadOnlyList<string> Disclosed,
    int Dropped, string? Model, int Unverifiable = 0);

/// <summary>
/// The end of a style round: the state the outcome rule saw, its decision, the assembled text (reverted sections included), the
/// indexes of the reverted sections and the violations of the whole text.
/// </summary>
internal sealed record StyleSettlement(StyleRoundState State, StyleDecision Decision, string Text, IReadOnlySet<int> Reverted,
    IReadOnlyList<StyleViolation> WholeViolations);

/// <summary>Everything recorded about one style iteration, in the order it is recorded.</summary>
internal sealed record StyleRound(StyleAttempt Attempt, StyleGuardResult? Guard = null, FidelityResult? Fidelity = null,
    StyleSettlement? Settlement = null);
