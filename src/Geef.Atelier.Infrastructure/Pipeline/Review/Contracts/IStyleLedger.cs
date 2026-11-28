using Geef.Atelier.Core.Domain.Review;

namespace Geef.Atelier.Infrastructure.Pipeline.Review;

/// <summary>The part of the run's ledger the style editor and the reviewers of a style round read and write. Thread-safe.</summary>
internal interface IStyleLedger
{
    /// <summary>The rubric of the run; <c>null</c> before the strategy advisor ran.</summary>
    ReviewRubric? Rubric { get; }

    /// <summary>The text of the best version; empty before the first version.</summary>
    string ChampionText { get; }

    /// <summary>The findings open on the best version, with their ids.</summary>
    IReadOnlyList<ReviewFinding> ChampionFindings { get; }

    /// <summary>The earlier version the run starts from, if any.</summary>
    ReviewPredecessor? Predecessor { get; }

    /// <summary>The style rounds so far, in the order of the iterations.</summary>
    IReadOnlyList<StyleRound> StyleRounds { get; }

    /// <summary>The style round of <paramref name="iteration"/>, or <c>null</c>.</summary>
    StyleRound? StyleRoundFor(int iteration);

    /// <summary>Starts the style round of <see cref="StyleAttempt.Iteration"/>; recorded by the style editor itself.</summary>
    void RecordStyleAttempt(StyleAttempt attempt);

    /// <summary>Adds the result of the checks without a model to the style round of <paramref name="iteration"/>.</summary>
    void RecordStyleGuard(int iteration, StyleGuardResult result);

    /// <summary>Adds the result of the fidelity comparison to the style round of <paramref name="iteration"/>.</summary>
    void RecordFidelity(int iteration, FidelityResult result);

    /// <summary>Notes the version of a prompt that was sent, for the report; <paramref name="name"/> is the tool or prompt name.</summary>
    void RecordPromptVersion(string name, string version);
}
