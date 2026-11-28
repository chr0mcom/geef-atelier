using Geef.Atelier.Core.Configuration;
using Geef.Atelier.Core.Domain.Checks;
using Geef.Atelier.Core.Domain.FactCheck;

namespace Geef.Atelier.Core.Domain.Review;

/// <summary>One criterion the text is checked against; <see cref="Source"/> is one of <see cref="CriterionSources"/>.</summary>
public sealed record ReviewCriterion(string Id, CriterionKind Kind, string Requirement, string? Quote, string Source,
    bool Downgraded = false, bool Forbids = false);

/// <summary>A word band derived from a length given in minutes, pages, words or characters, with the assumption behind it.</summary>
public sealed record DerivedLength(LengthConstraint Band, string Assumption, string Quote);

/// <summary>The standard the text of a run is checked against; <see cref="Dropped"/> counts criteria left out by a cap or as repeats.</summary>
public sealed record ReviewRubric(string TextType, string? LektoratTextsorte, string Reader, string Purpose,
    IReadOnlyList<ReviewCriterion> Criteria, bool StructureFixed, DerivedLength? Length,
    IReadOnlyList<string> Risks, IReadOnlyList<string> Advice, RubricOrigin Origin, int Dropped = 0);

/// <summary>Turns the proposal of the strategy advisor into the rubric of a run.</summary>
public static class RubricRules
{
    /// <summary>Checks the proposal against the material and the rules code already checks.</summary>
    public static ReviewRubric Verify(ProposedRubric proposed, FactMaterial material, OrderConstraints constraints,
        string? revisionHint, ReviewOptions options) => throw new NotImplementedException();

    /// <summary>The rubric of a run whose strategy advisor failed.</summary>
    public static ReviewRubric Fallback(string? revisionHint) => throw new NotImplementedException();
}
