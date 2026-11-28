using Geef.Atelier.Core.Domain.Review;
using static Geef.Atelier.Tests.Review.Rules.ReviewRuleTestData;

namespace Geef.Atelier.Tests.Review.Rules;

public sealed class OutcomeRuleTests
{
    private static readonly IReadOnlySet<FindingSource> Two = new HashSet<FindingSource> { FindingSource.Requirements, FindingSource.Reader };

    private static readonly CriterionVerdict[] Met = [new("C1", "met", "x"), new("C2", "violated", null)];

    [Fact]
    public void Converged_with_open_hints_and_two_reviewers_in_both_rounds() =>
        Assert.True(OutcomeRule.IsConverged([Finding("F1", FindingSource.Reader, "x")], Met, Two, Two));

    [Fact]
    public void An_open_blocking_finding_prevents_it() =>
        Assert.False(OutcomeRule.IsConverged([Finding("F1", FindingSource.Facts, "x", FindingDisposition.Blocking)], Met, Two, Two));

    [Fact]
    public void An_asked_criterion_without_a_judgement_prevents_it_an_expected_one_does_not()
    {
        var rubric = Rubric(Asked("C1", "a"), Asked("C2", "b"), Expected("C3", "c"));
        CriterionVerdict[] expectedOpen = [.. Met, new("C3", "not_judged", null)];

        Assert.True(OutcomeRule.IsConverged([], expectedOpen, Two, Two, rubric));
        Assert.False(OutcomeRule.IsConverged([], expectedOpen, Two, Two));
        Assert.False(OutcomeRule.IsConverged([], [Met[0], new CriterionVerdict("C2", "not_judged", null)], Two, Two, rubric));
        Assert.False(OutcomeRule.IsConverged([], [Met[0]], Two, Two, rubric));
    }

    [Theory]
    [InlineData(new[] { FindingSource.Requirements, FindingSource.Checks }, false)]
    [InlineData(new[] { FindingSource.Facts, FindingSource.Reader }, false)]
    [InlineData(new[] { FindingSource.Facts, FindingSource.Requirements }, true)]
    public void Two_model_reviewers_with_the_requirements_review_are_needed_in_both_rounds(FindingSource[] answered, bool enough)
    {
        var set = answered.ToHashSet();

        Assert.Equal(enough, OutcomeRule.IsConverged([], Met, set, Two));
        Assert.Equal(enough, OutcomeRule.IsConverged([], Met, Two, set));
    }
}
