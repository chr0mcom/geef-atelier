using Geef.Atelier.Core.Configuration;
using Geef.Atelier.Core.Domain.Review;
using Geef.Atelier.Core.Domain.Review.Style;
using static Geef.Atelier.Tests.Review.Rules.ReviewRuleTestData;

namespace Geef.Atelier.Tests.Review.Rules;

public sealed class FidelityFindingFilterTests
{
    private static readonly StyleSection[] Sections =
    [
        new(0, "Die Miete steigt auf 775 Euro, sofern Sie bis April zusagen.", "Die Miete steigt auf 775 Euro."),
        new(2, "Der Hof wird gepflastert. Ein Beispiel: Fahrräder stehen dann trocken.", "Der Hof wird gepflastert. Das lobt der Verein Kranich."),
    ];

    private static readonly string Original = string.Join("\n\n", Sections.Select(s => s.Original));

    private static FidelityDifference Difference(string kind, int part = 1, string? before = null, string? after = null,
        string? item = null, string? category = null, string? criterion = null, string? missing = null) =>
        new(part, kind, before, after, item, category, criterion, missing, "Unterschied.");

    private static (IReadOnlyList<StyleViolation> Violations, IReadOnlyList<string> Disclosed, int Dropped, int Unverifiable) Apply(
        IReadOnlyList<FidelityDifference> proposed, ReviewRubric? rubric = null, IReadOnlyList<string>? keep = null) =>
        FidelityFindingFilter.Apply(proposed, Sections, Original, rubric ?? Rubric(), keep ?? [], new StylePassOptions());

    [Fact]
    public void Reports_that_cannot_be_checked_count_as_unverifiable_and_refuted_ones_do_not()
    {
        var unfindable = Apply([Difference("changed", 1, "Die Zusage wurde deutlich abgeschwächt.", "Jetzt ist es nur eine Absicht.")]);
        var refuted = Apply([Difference("lost", 2, "Fahrräder stehen dann trocken"), Difference("added", 1, after: "x")]);

        Assert.Equal((1, 1), (unfindable.Dropped, unfindable.Unverifiable));
        Assert.Equal(1, refuted.Unverifiable);
    }

    [Fact]
    public void A_change_needs_both_passages()
    {
        var result = Apply(
        [
            Difference("changed", 1, "sofern Sie bis April zusagen", "Die Miete steigt auf 775 Euro."),
            Difference("changed", 1, "gibt es im Original gar nicht", "Die Miete steigt auf 775 Euro."),
            Difference("changed", 1, "Die Miete steigt auf 775 Euro", "Die Miete steigt auf 775 Euro"),
        ]);

        var violation = Assert.Single(result.Violations);
        Assert.Equal((StyleViolationCategories.Changed, 0), (violation.Category, violation.Section));
        Assert.Equal(2, result.Dropped);
    }

    [Fact]
    public void A_wrong_part_number_is_corrected_from_the_quotes()
    {
        var result = Apply([Difference("added", 1, after: "Das lobt der Verein Kranich.", item: "Verein Kranich")]);

        Assert.Equal(2, Assert.Single(result.Violations).Section);
    }

    [Fact]
    public void Something_added_needs_a_named_new_item_that_the_original_does_not_state()
    {
        var result = Apply(
        [
            Difference("added", 2, after: "Das lobt der Verein Kranich.", item: "Verein Kranich"),
            Difference("added", 2, after: "Das lobt der Verein Kranich.", item: null),
            Difference("added", 1, after: "Die Miete steigt auf 775 Euro.", item: "775 Euro"),
            Difference("added", 2, after: "Das steht nirgends im neuen Text hier.", item: "Neues"),
        ]);

        Assert.Single(result.Violations);
        Assert.Equal("Das lobt der Verein Kranich.", result.Violations[0].Found);
        Assert.Null(result.Violations[0].Original);
        Assert.Equal(3, result.Dropped);
    }

    [Fact]
    public void A_new_item_that_only_resembles_a_passage_of_the_original_is_new()
    {
        const string before = "Die Anmeldung ist für alle Familien aus dem Viertel bis zum Ende im April möglich.";
        const string after = "Die Anmeldung ist für alle Familien aus dem Viertel bis zum Ende im Juni möglich.";

        var result = FidelityFindingFilter.Apply([Difference("added", 1, after: after, item: after)],
            [new StyleSection(0, before, after)], before, Rubric(), [], new StylePassOptions());

        Assert.Single(result.Violations);
    }

    [Theory]
    [InlineData("condition")]
    [InlineData("example")]
    [InlineData("definition")]
    [InlineData("position")]
    [InlineData("figure")]
    public void A_listed_loss_is_a_violation(string category)
    {
        var result = Apply([Difference("lost", 2, "Ein Beispiel: Fahrräder stehen dann trocken.", category: category)]);

        var violation = Assert.Single(result.Violations);
        Assert.Equal("Ein Beispiel: Fahrräder stehen dann trocken.", violation.Original);
        Assert.Equal(2, violation.Section);
    }

    [Fact]
    public void Other_losses_are_only_disclosed_up_to_two()
    {
        var result = Apply(
        [
            Difference("lost", 1, "sofern Sie bis April zusagen", category: "other"),
            Difference("lost", 2, "Ein Beispiel: Fahrräder stehen dann trocken.", category: "mystery"),
            Difference("lost", 2, "Fahrräder stehen dann trocken", category: null),
            Difference("lost", 1, "Die Miete steigt auf 775 Euro", category: "figure"),
        ]);

        Assert.Equal(2, result.Disclosed.Count);
        Assert.Single(result.Violations);
        Assert.Equal(1, result.Dropped);
    }

    [Fact]
    public void A_protected_passage_that_went_entirely_is_no_violation()
    {
        var result = Apply([Difference("lost", 2, "Fahrräder stehen dann trocken", category: "example")],
            keep: ["Ein Beispiel: Fahrräder stehen dann trocken."]);

        Assert.Empty(result.Violations);
        Assert.Empty(result.Disclosed);
    }

    [Fact]
    public void A_broken_requirement_counts_only_for_a_criterion_that_was_asked()
    {
        var rubric = Rubric(Asked("C1", "Die Frist April steht drin."), Expected("C2", "Freundlich."),
            RubricRules.Fallback("Neuer Ton.").Criteria[1] with { Id = "C3" });

        var result = Apply(
        [
            Difference("requirement_broken", 1, after: "Die Miete steigt auf 775 Euro.", criterion: "C1"),
            Difference("requirement_broken", 0, criterion: "C1", missing: "Die Frist."),
            Difference("requirement_broken", 1, criterion: "C2", missing: "Ton."),
            Difference("requirement_broken", 1, criterion: "C3", missing: "Alles andere."),
            Difference("requirement_broken", 1, criterion: "C9", missing: "?"),
            Difference("requirement_broken", 1, criterion: "C1"),
            Difference("praise", 1),
        ], rubric);

        Assert.Equal([0, StyleViolation.WholeText], result.Violations.Select(v => v.Section));
        Assert.All(result.Violations, v => Assert.Equal("Die Frist April steht drin.", v.Original));
        Assert.Equal(5, result.Dropped);
    }
}
