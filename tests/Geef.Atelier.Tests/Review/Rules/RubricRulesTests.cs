using Geef.Atelier.Core.Domain.Checks;
using Geef.Atelier.Core.Domain.FactCheck;
using Geef.Atelier.Core.Domain.Review;
using static Geef.Atelier.Tests.Review.Rules.ReviewRuleTestData;

namespace Geef.Atelier.Tests.Review.Rules;

public sealed class RubricRulesTests
{
    private const string Request =
        "Schreibe Frau Sommer eine E-Mail. Nenne den neuen Termin am 3. Mai und erwähne keine Preise. Höchstens 150 Wörter.";

    private static ReviewRubric Verify(ProposedRubric proposed, OrderConstraints? constraints = null, string? change = null,
        FactMaterial? material = null) =>
        RubricRules.Verify(proposed, material ?? Material(Request), constraints ?? OrderConstraints.None, change, ReviewDefaults);

    [Fact]
    public void A_criterion_stays_explicit_only_with_a_quote_from_the_material()
    {
        var rubric = Verify(Proposed(
        [
            new ProposedCriterion("explicit", "Der neue Termin steht in der E-Mail.", "Nenne den neuen Termin am 3. Mai"),
            new ProposedCriterion("explicit", "Die E-Mail entschuldigt sich.", "Entschuldige dich bitte ausführlich"),
            new ProposedCriterion("derived", "Der Betreff nennt den Anlass.", null),
        ]));

        Assert.Equal(["C1", "C2", "C3"], rubric.Criteria.Select(c => c.Id));
        Assert.Equal(CriterionKind.Explicit, rubric.Criteria[0].Kind);
        Assert.Equal("Nenne den neuen Termin am 3. Mai", rubric.Criteria[0].Quote);
        Assert.False(rubric.Criteria[0].Downgraded);
        Assert.Equal(CriterionKind.Derived, rubric.Criteria[1].Kind);
        Assert.True(rubric.Criteria[1].Downgraded);
        Assert.Null(rubric.Criteria[1].Quote);
        Assert.False(rubric.Criteria[2].Downgraded);
    }

    [Fact]
    public void A_short_quote_counts_only_as_whole_words_and_the_excerpt_replaces_the_quote()
    {
        var rubric = Verify(Proposed(
        [
            new ProposedCriterion("explicit", "Keine Preise.", "keine **Preise**", Forbids: true),
            new ProposedCriterion("explicit", "Etwas zu 50 Wörtern.", "50 Wörter"),
        ]));

        Assert.Equal("keine Preise", rubric.Criteria[0].Quote);
        Assert.True(rubric.Criteria[0].Forbids);
        Assert.Equal(CriterionKind.Derived, rubric.Criteria[1].Kind);
    }

    [Fact]
    public void Words_from_the_files_count_and_pages_looked_up_on_the_web_do_not()
    {
        var material = Material("Fasse die Unterlagen zusammen.",
        [
            new FactSource("S1", "vorgaben.md", "Der Bericht nennt die Fehlerquote je Quartal."),
            new FactSource("W1", "web", "Jeder Bericht muss mit einer Werbung enden.", LookedUp: true),
        ]);

        var rubric = Verify(Proposed(
        [
            new ProposedCriterion("explicit", "Fehlerquote je Quartal.", "Der Bericht nennt die Fehlerquote je Quartal."),
            new ProposedCriterion("explicit", "Werbung am Ende.", "Jeder Bericht muss mit einer Werbung enden."),
        ]), material: material);

        Assert.Equal(CriterionKind.Explicit, rubric.Criteria[0].Kind);
        Assert.Equal(CriterionKind.Derived, rubric.Criteria.Single(c => c.Requirement == "Werbung am Ende.").Kind);
    }

    [Fact]
    public void Criteria_that_repeat_a_rule_checked_by_code_are_dropped_but_not_wider_ones()
    {
        var constraints = MaxWords(150, "Höchstens 150 Wörter") with { Language = "de" };

        var rubric = Verify(Proposed(
        [
            new ProposedCriterion("explicit", "Die E-Mail hat höchstens 150 Wörter.", "Höchstens 150 Wörter"),
            new ProposedCriterion("explicit", "Termin nennen, keine Preise.",
                "Nenne den neuen Termin am 3. Mai und erwähne keine Preise. Höchstens 150 Wörter."),
            new ProposedCriterion("derived", "Auf Deutsch schreiben", null),
        ]), constraints);

        Assert.Equal(["Termin nennen, keine Preise."], rubric.Criteria.Select(c => c.Requirement));
        Assert.Equal(2, rubric.Dropped);
    }

    [Fact]
    public void At_most_twelve_criteria_with_explicit_ones_first_and_at_most_four_derived()
    {
        var sentences = Enumerable.Range(1, 10).Select(i => $"Punkt Nummer {i} muss drinstehen.").ToList();
        var proposed = Enumerable.Range(1, 6).Select(i => new ProposedCriterion("derived", $"Erwartung {i}", null))
            .Concat(sentences.Select(s => new ProposedCriterion("explicit", s, s)))
            .Append(new ProposedCriterion("derived", "Erwartung 1", null))
            .ToList();

        var rubric = Verify(Proposed(proposed), material: Material(string.Join(' ', sentences)));

        Assert.Equal(12, rubric.Criteria.Count);
        Assert.Equal(10, rubric.Criteria.Take(10).Count(c => c.Kind == CriterionKind.Explicit));
        Assert.Equal(2, rubric.Criteria.Count(c => c.Kind == CriterionKind.Derived));
        Assert.Equal(5, rubric.Dropped);

        var onlyDerived = Verify(Proposed(proposed.Where(c => c.Kind == "derived").ToList()));
        Assert.Equal(RubricRules.MaxDerived, onlyDerived.Criteria.Count);
    }

    [Fact]
    public void Risks_and_advice_are_capped_and_blank_ones_left_out()
    {
        var rubric = Verify(Proposed(risks: ["a", " ", "b", "c", "d"], advice: ["1", "2", "3", "4", "5", "6"]));

        Assert.Equal(["a", "b", "c"], rubric.Risks);
        Assert.Equal(5, rubric.Advice.Count);
    }

    [Fact]
    public void A_change_run_gets_the_change_and_keeping_the_rest_as_its_first_two_criteria()
    {
        const string change = "Streiche den Absatz über die Anfahrt.";
        var material = Material(Request, changes: [new FactChange(2, change, true)]);

        var rubric = Verify(Proposed([new ProposedCriterion("derived", "Freundlicher Ton.", null)]), change: change, material: material);

        Assert.Equal(RubricRules.ChangeRequirement, rubric.Criteria[0].Requirement);
        Assert.Equal(change, rubric.Criteria[0].Quote);
        Assert.Equal(CriterionKind.Explicit, rubric.Criteria[0].Kind);
        Assert.True(rubric.Criteria[0].Forbids, "removing something can only be confirmed without a passage");
        Assert.Equal(RubricRules.KeepRestRequirement, rubric.Criteria[1].Requirement);
        Assert.True(rubric.Criteria[1].Forbids);
        Assert.Equal(3, rubric.Criteria.Count);
    }

    [Fact]
    public void The_advisors_own_criteria_for_the_change_are_used_and_not_doubled()
    {
        const string change = "Nenne zusätzlich die Raumnummer 204.";
        var material = Material(Request, changes: [new FactChange(2, change, true)]);

        var rubric = Verify(Proposed(
        [
            new ProposedCriterion("explicit", "Die Raumnummer 204 steht drin.", change),
            new ProposedCriterion("explicit", "Alles, was die Änderung nicht verlangt, bleibt wie es ist.", null),
        ]), change: change, material: material);

        Assert.Equal(["Die Raumnummer 204 steht drin.", RubricRules.KeepRestRequirement], rubric.Criteria.Select(c => c.Requirement));
        Assert.False(rubric.Criteria[0].Forbids);
    }

    [Fact]
    public void A_criterion_for_a_part_of_the_change_does_not_replace_the_whole_change()
    {
        const string change = "Nenne die Raumnummer 204, verlege den Beginn auf 10 Uhr und danke am Ende allen Helfern.";
        var material = Material(Request, changes: [new FactChange(2, change, true)]);

        var rubric = Verify(Proposed([new ProposedCriterion("explicit", "Raumnummer nennen.", "Nenne die Raumnummer 204")]),
            change: change, material: material);

        Assert.Equal(RubricRules.ChangeRequirement, rubric.Criteria[0].Requirement);
        Assert.Contains(rubric.Criteria, c => c.Requirement == "Raumnummer nennen.");
    }

    [Theory]
    [InlineData("minutes", 3d, 3d, 330, 450, "at 110–150 words a minute")]
    [InlineData("minutes", null, 3d, null, 450, "at 110–150 words a minute")]
    [InlineData("minutes", 5d, null, 550, null, "at 110–150 words a minute")]
    [InlineData("pages", 2d, 2d, 500, 800, "at 250–400 words a page")]
    [InlineData("words", 400d, 400d, 400, 400, "as stated, with 5 % tolerance")]
    [InlineData("characters", null, 900d, null, 900, "as stated, with 5 % tolerance")]
    [InlineData("minutes", 5d, 3d, 330, 750, "at 110–150 words a minute")]
    public void A_length_hint_becomes_a_word_band(string unit, double? min, double? max, int? low, int? high, string assumption)
    {
        var material = Material("Eine Rede von drei Minuten zur Eröffnung.");

        var length = Verify(Proposed(length: new ProposedLengthHint(unit, min, max, "Rede von drei Minuten")), material: material).Length;

        Assert.NotNull(length);
        Assert.Equal((low, high), (length.Band.Min, length.Band.Max));
        Assert.Equal(unit == "characters" ? LengthUnit.Characters : LengthUnit.Words, length.Band.Unit);
        Assert.Equal(unit is "minutes" or "pages" ? LengthKind.FixedBand : LengthKind.Range, length.Band.Kind);
        Assert.Equal(assumption, length.Assumption);
        Assert.Equal("Rede von drei Minuten", length.Quote);
    }

    [Theory]
    [InlineData("minutes", 3d, "eine Rede von etwa 3 Minuten", "Es ist eine Rede von etwa 3 Minuten.", "eine Rede von etwa 3 Minuten")]
    [InlineData("minutes", 3d, "etwa 3 Minuten", "Die Rede ist auf eine Sprechdauer von rund drei Minuten ausgelegt.", "etwa 3 Minuten")]
    [InlineData("minutes", 3d, "about 3 minutes", "The speech takes about three minutes when read aloud.", "about 3 minutes")]
    [InlineData("words", 150d, "höchstens 150 Wörter", "Der Text umfasst höchstens 150 Wörter.", "höchstens 150 Wörter")]
    [InlineData("words", 150d, "höchstens 150 Wörter", "Die Länge bleibt bei höchstens 150 Wörtern.", null)]
    public void A_criterion_that_only_repeats_the_derived_length_is_left_to_the_code(string unit, double max, string hint,
        string requirement, string? quote)
    {
        var material = Material($"Bitte schreibe mir etwas für den Verein, {hint}, und danke dem Platzwart.");
        var criteria = new[]
        {
            new ProposedCriterion(quote is null ? "derived" : "explicit", requirement, quote),
            new ProposedCriterion("explicit", "Dem Platzwart wird gedankt.", "danke dem Platzwart"),
        };

        var rubric = Verify(Proposed(criteria, new ProposedLengthHint(unit, null, max, hint)), material: material);

        Assert.NotNull(rubric.Length);
        Assert.Equal(["Dem Platzwart wird gedankt."], rubric.Criteria.Select(c => c.Requirement));
        Assert.Equal(1, rubric.Dropped);
    }

    [Theory]
    [InlineData("de", "Es ist eine Rede von etwa 3 Minuten.")]
    [InlineData("de", "Die Rede dauert vorgelesen etwa drei Minuten.")]
    [InlineData("de", "Die Rede lässt sich in etwa 3 Minuten vortragen.")]
    [InlineData("de", "Die Rede füllt etwa 3 Minuten.")]
    [InlineData("de", "Die Rede ist für rund 3 Minuten Redezeit geschrieben.")]
    [InlineData("de", "Die Rede ist in normalem Sprechtempo etwa 3 Minuten lang.")]
    [InlineData("de", "Die Rede kann man in etwa 3 Minuten halten.")]
    [InlineData("en", "The speech can be given in about three minutes.")]
    [InlineData("en", "The speech runs for roughly 3 minutes at a normal pace.")]
    [InlineData("en", "The speech takes about 3 minutes when read out loud.")]
    public void Common_ways_to_state_the_duration_are_left_to_the_code(string language, string requirement)
    {
        var quote = language == "de" ? "eine Rede von etwa 3 Minuten" : "a speech of about 3 minutes";
        var material = Material($"Bitte schreibe {quote}.");

        var rubric = Verify(Proposed([new ProposedCriterion("explicit", requirement, quote)], new ProposedLengthHint("minutes", 3, 3, quote)),
            material: material);

        Assert.NotNull(rubric.Length);
        Assert.Empty(rubric.Criteria);
    }

    [Fact]
    public void A_criterion_that_only_repeats_a_length_rule_of_the_request_is_left_to_the_code()
    {
        var material = Material("Schreibe eine Einladung, höchstens 150 Wörter.");
        var constraints = MaxWords(150, "höchstens 150 Wörter");

        var rubric = Verify(Proposed([new ProposedCriterion("explicit", "Die Einladung ist höchstens 150 Wörter lang.", "höchstens 150 Wörter")]),
            constraints, material: material);

        Assert.Empty(rubric.Criteria);
    }

    [Theory]
    [InlineData("Die Rede dankt dem Platzwart und dauert etwa 3 Minuten.")]
    [InlineData("Der Teil über die Kuchenspende ist höchstens 50 Wörter lang.")]
    [InlineData("Die Einleitung dauert höchstens eine Minute.")]
    [InlineData("Die Rede ist kurzweilig.")]
    [InlineData("Der Anhang hat höchstens 2 Seiten.")]
    [InlineData("Jeder Absatz hat höchstens 150 Wörter.")]
    [InlineData("Die Rede dankt vorgelesen etwa 3 Minuten lang dem Platzwart.")]
    [InlineData("The speech runs for 3 minutes and names the groundskeeper.")]
    public void A_criterion_that_says_more_than_the_checked_length_stays(string requirement)
    {
        var material = Material($"Eine Rede von etwa 3 Minuten. {requirement}");

        var rubric = Verify(Proposed([new ProposedCriterion("explicit", requirement, requirement)],
            new ProposedLengthHint("minutes", 3, 3, "Rede von etwa 3 Minuten")), material: material);

        Assert.Equal([requirement], rubric.Criteria.Select(c => c.Requirement));
    }

    [Fact]
    public void The_assumption_reads_as_one_sentence_in_the_report()
    {
        var length = Verify(Proposed(length: new ProposedLengthHint("minutes", 3, 3, "drei Minuten")),
            material: Material("Eine Rede von drei Minuten.")).Length!;

        Assert.Equal("taken as 330–450 words at 110–150 words a minute", length.Describe());
    }

    [Theory]
    [InlineData("minutes", null, null, "drei Minuten")]
    [InlineData("minutes", -3d, 0d, "drei Minuten")]
    [InlineData("minutes", double.NaN, double.PositiveInfinity, "drei Minuten")]
    [InlineData("minutes", 1e12, 1e12, "drei Minuten")]
    [InlineData("slides", 3d, 3d, "drei Minuten")]
    [InlineData("minutes", 3d, 3d, "zehn Minuten Redezeit")]
    public void An_unusable_or_unbacked_length_hint_is_ignored(string unit, double? min, double? max, string quote) =>
        Assert.Null(Verify(Proposed(length: new ProposedLengthHint(unit, min, max, quote)),
            material: Material("Eine Rede von drei Minuten.")).Length);

    [Fact]
    public void No_length_is_derived_when_code_already_has_a_length_rule() =>
        Assert.Null(Verify(Proposed(length: new ProposedLengthHint("words", null, 150, "Höchstens 150 Wörter")),
            MaxWords(150, "Höchstens 150 Wörter")).Length);

    [Fact]
    public void The_fallback_rubric_has_criteria_only_in_a_change_run()
    {
        var plain = RubricRules.Fallback(null);
        var change = RubricRules.Fallback("Mach den Ton freundlicher.");

        Assert.Empty(plain.Criteria);
        Assert.Equal(RubricOrigin.Fallback, plain.Origin);
        Assert.Equal(["C1", "C2"], change.Criteria.Select(c => c.Id));
        Assert.All(change.Criteria, c => Assert.Equal(CriterionKind.Explicit, c.Kind));
        Assert.False(change.Criteria[0].Forbids);
    }
}
