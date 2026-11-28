using Geef.Atelier.Core.Configuration;
using Geef.Atelier.Core.Domain.Checks;
using Geef.Atelier.Core.Domain.Review;
using Geef.Atelier.Core.Domain.Review.Style;
using Geef.Atelier.Infrastructure.Pipeline.Review;
using Geef.Atelier.Infrastructure.Pipeline.Review.Style;
using static Geef.Atelier.Tests.Review.StyleRound.StyleRoundDoubles;
using LedgerRound = Geef.Atelier.Infrastructure.Pipeline.Review.StyleRound;

namespace Geef.Atelier.Tests.Review.StyleRound;

public sealed class StyleConstraintsBuilderTests
{
    private const string Champion =
        "Sehr geehrte Frau Sommer,\n\nIhr Mietvertrag für die Wohnung läuft zum 31. August aus und wird nicht automatisch verlängert.\n\n"
        + "Die Kaltmiete steigt auf 775 Euro. Bitte melden Sie sich bis zum 30. April bei uns, wenn Sie bleiben wollen.";

    private static OrderConstraints Constraints(LengthConstraint? length = null, params TermRule[] required) =>
        OrderConstraints.None with { Length = length, RequiredTerms = required };

    private static StyleConstraints Build(FakeStyleLedger ledger, StyleEditInput? input = null, StylePassOptions? options = null) =>
        StyleConstraintsBuilder.Build(input ?? Input(), ledger, options ?? new StylePassOptions()).Constraints;

    [Fact]
    public void Without_rules_there_are_no_conditions()
    {
        var constraints = Build(new FakeStyleLedger { ChampionText = Champion });

        Assert.Null(constraints.Length);
        Assert.Equal(DraftCheckEvaluator.CountWords(Champion), constraints.CurrentCount);
        Assert.Empty(constraints.RequiredTerms);
        Assert.Empty(constraints.KeepOrDrop);
        Assert.Empty(constraints.NewPassages);
        Assert.Empty(constraints.RetryLines);
        Assert.False(constraints.StructureFixed || constraints.NotGerman || constraints.AlreadyEdited || constraints.Excerpt);
        Assert.Empty(StyleConstraintsBuilder.Kinds([constraints]));
    }

    [Fact]
    public void The_length_rule_of_the_request_wins_over_the_derived_length()
    {
        var asked = new LengthConstraint(LengthUnit.Characters, null, 600, "höchstens 600 Zeichen", LengthKind.AtMost);
        var derived = new DerivedLength(new LengthConstraint(LengthUnit.Words, 30, 50, "eine halbe Minute"), "assumed", "eine halbe Minute");
        var ledger = new FakeStyleLedger { ChampionText = Champion, Rubric = Rubric() with { Length = derived } };

        var withRule = Build(ledger, Input(constraints: Constraints(asked)));
        var derivedOnly = Build(ledger);

        Assert.Equal(asked, withRule.Length);
        Assert.Equal(DraftCheckEvaluator.CountCharacters(Champion), withRule.CurrentCount);
        Assert.Equal(derived.Band, derivedOnly.Length);
        Assert.Equal(DraftCheckEvaluator.CountWords(Champion), derivedOnly.CurrentCount);
    }

    [Fact]
    public void In_a_run_that_changes_an_earlier_version_a_length_the_text_no_longer_keeps_is_no_condition()
    {
        var kept = new LengthConstraint(LengthUnit.Words, null, 200, "höchstens 200 Wörter", LengthKind.AtMost);
        var missed = new LengthConstraint(LengthUnit.Words, 400, null, "mindestens 400 Wörter", LengthKind.AtLeast);
        var ledger = new FakeStyleLedger { ChampionText = Champion };

        Assert.Equal(kept, Build(ledger, Input(constraints: Constraints(kept), revision: true, seed: "alt")).Length);
        Assert.Null(Build(ledger, Input(constraints: Constraints(missed), revision: true, seed: "alt")).Length);
        Assert.Equal(missed, Build(ledger, Input(constraints: Constraints(missed))).Length);
    }

    [Fact]
    public void Only_required_words_the_text_has_are_to_be_kept()
    {
        var rules = Constraints(null, new TermRule("Kaltmiete", "q1"), new TermRule("Kaution", "q2"), new TermRule("Frau Sommer", "q3"));

        var constraints = Build(new FakeStyleLedger { ChampionText = Champion }, Input(constraints: rules));

        Assert.Equal(["Kaltmiete", "Frau Sommer"], constraints.RequiredTerms);
    }

    [Fact]
    public void Open_fact_passages_stay_or_go()
    {
        var ledger = new FakeStyleLedger
        {
            ChampionText = Champion,
            ChampionFindings =
            [
                FactFinding("wird nicht automatisch verlängert"),
                FactFinding("wird nicht automatisch verlängert", FindingDisposition.Blocking),
                FactFinding("steigt auf 800 Euro", FindingDisposition.Unverified),
                FactFinding("Die Kaltmiete") with { Source = FindingSource.Reader },
            ],
        };

        var constraints = Build(ledger);

        Assert.Equal(["wird nicht automatisch verlängert"], constraints.KeepOrDrop);
    }

    [Fact]
    public void Fixed_headings_and_a_text_that_is_not_German_become_conditions()
    {
        const string english = "The library will open until ten on two days of the week, and this is a pilot that we have planned for "
            + "six months. It costs more, but the visitors have asked for it and we want to see how they use it.";
        var ledger = new FakeStyleLedger { ChampionText = english, Rubric = Rubric() with { StructureFixed = true } };

        var constraints = Build(ledger);

        Assert.True(constraints.StructureFixed);
        Assert.True(constraints.NotGerman);
        Assert.Equal([StyleAuflagenKinds.Headings, StyleAuflagenKinds.NotGerman], StyleConstraintsBuilder.Kinds([constraints]));
    }

    [Theory]
    [InlineData(true, true, true, true, true)]
    [InlineData(false, true, true, true, true)]
    [InlineData(false, true, true, false, false)]
    [InlineData(true, false, true, true, false)]
    [InlineData(true, true, false, true, false)]
    public void The_note_about_an_edited_text_is_only_for_a_text_that_builds_on_an_edited_version(bool revision, bool delivered,
        bool switchedOn, bool buildsOnIt, bool expected)
    {
        var seed = !buildsOnIt ? null
            : "Sehr geehrte Frau Sommer,\n\nIhr Mietvertrag für die Wohnung läuft zum 31. August aus und wird nicht automatisch verlängert.";
        var ledger = new FakeStyleLedger { ChampionText = Champion, Predecessor = new ReviewPredecessor(1, null, delivered, false) };

        var constraints = Build(ledger, Input(revision: revision, seed: seed),
            new StylePassOptions { AlreadyEditedNote = switchedOn });

        Assert.Equal(expected, constraints.AlreadyEdited);
        if (expected)
            Assert.StartsWith("Die Kaltmiete steigt auf 775 Euro.", Assert.Single(constraints.NewPassages), StringComparison.Ordinal);
        else
            Assert.Empty(constraints.NewPassages);
    }

    [Fact]
    public void New_passages_are_cut_to_two_hundred_characters()
    {
        var champion = "alt\n\n" + string.Join(' ', Enumerable.Repeat("Wort", 100));
        var ledger = new FakeStyleLedger { ChampionText = champion, Predecessor = new ReviewPredecessor(1, null, true, false) };

        var passage = Assert.Single(Build(ledger, Input(revision: true, seed: "alt")).NewPassages);

        Assert.True(passage.Length <= StyleConstraintsBuilder.MaxNewPassageChars);
        Assert.EndsWith("…", passage, StringComparison.Ordinal);
    }

    [Fact]
    public void A_second_attempt_names_what_the_first_one_broke()
    {
        var ledger = new FakeStyleLedger
        {
            ChampionText = Champion,
            Rubric = Rubric(Explicit("C1", "Die Frist wird genannt.")),
        };
        ledger.Add(new LedgerRound(
            Attempt(3),
            new StyleGuardResult([],
            [
                new StyleViolation(StyleViolationCategories.Number, "775 Euro", "780 Euro", 0),
                new StyleViolation(StyleViolationCategories.Shrink, null, null, 0),
                new StyleViolation(StyleViolationCategories.Placeholder, null, "[Name]", 0),
            ]),
            new FidelityResult(false,
            [
                new StyleViolation(StyleViolationCategories.Lost, "bis zum 30. April", null, 0),
                new StyleViolation(StyleViolationCategories.Added, null, "Wir freuen uns\nauf Sie.", 0),
                new StyleViolation(StyleViolationCategories.RequirementBroken, "C1", null, StyleViolation.WholeText),
            ], [], 0, "sonnet"),
            new StyleSettlement(new StyleRoundState(1, false, false, false, 1, 1, 1, true, true),
                new StyleDecision(null, null, true), Champion, new HashSet<int> { 0 },
                [new StyleViolation(StyleViolationCategories.CheckRegression, "höchstens 600 Zeichen", null, StyleViolation.WholeText)])));

        var constraints = Build(ledger, Input(iteration: 4, attempt: 2));

        Assert.Equal(
        [
            "- Im vorigen Durchgang verändert und jetzt beizubehalten: „775 Euro“.",
            "- Der vorige Durchgang hat zu viel gestrichen. Streiche nur Sätze, die keine Angabe tragen.",
            "- Diese Aussage stand im vorigen Durchgang im Text, aber nicht im Original, und entfällt: „[Name]“.",
            "- Diese Angabe fehlte im vorigen Durchgang und steht wieder im Text: „bis zum 30. April“.",
            "- Diese Aussage stand im vorigen Durchgang im Text, aber nicht im Original, und entfällt: „Wir freuen uns auf Sie.“.",
            "- Diese Vorgabe bleibt erfüllt: Die Frist wird genannt.",
            "- Diese Vorgabe bleibt erfüllt: höchstens 600 Zeichen.",
        ], constraints.RetryLines);
        Assert.Contains(StyleAuflagenKinds.Retry, StyleConstraintsBuilder.Kinds([constraints]));
    }

    [Fact]
    public void A_second_attempt_after_a_service_failure_adds_nothing()
    {
        var ledger = new FakeStyleLedger { ChampionText = Champion };
        ledger.Add(new LedgerRound(Attempt(3) with { Outcome = StyleCallOutcome.ServiceFailed }));

        Assert.Empty(Build(ledger, Input(iteration: 4, attempt: 2)).RetryLines);
    }

    [Fact]
    public void A_piece_gets_its_share_of_the_length_and_only_what_concerns_it()
    {
        var first = string.Join(' ', Enumerable.Repeat("eins", 300)) + " Kaltmiete und Passage A.";
        var second = string.Join(' ', Enumerable.Repeat("zwei", 100)) + " Passage B.";
        var count = DraftCheckEvaluator.CountWords(first) + DraftCheckEvaluator.CountWords(second);
        var whole = new StyleConstraints(new LengthConstraint(LengthUnit.Words, 300, 400, "q"), count, ["Kaltmiete"],
            ["Passage B.", "nirgends"], false, false, false, [], false, ["ignored"]);
        var retry = new List<StyleConstraintsBuilder.RetryLine> { new("- a", "Passage A."), new("- allgemein", null) };

        var one = StyleConstraintsBuilder.ForPiece(whole, retry, [first, second], 0);
        var two = StyleConstraintsBuilder.ForPiece(whole, retry, [first, second], 1);

        Assert.True(one.Excerpt && two.Excerpt);
        Assert.Equal(DraftCheckEvaluator.CountWords(first), one.CurrentCount);
        Assert.True(one.Length!.Min > two.Length!.Min && one.Length.Max > two.Length.Max);
        Assert.True(one.Length.Min + two.Length.Min <= 300);
        Assert.True(one.Length.Max + two.Length.Max >= 400);
        Assert.Equal(["Kaltmiete"], one.RequiredTerms);
        Assert.Empty(two.RequiredTerms);
        Assert.Equal(["nirgends"], one.KeepOrDrop);
        Assert.Equal(["Passage B.", "nirgends"], two.KeepOrDrop);
        Assert.Equal(["- a", "- allgemein"], one.RetryLines);
        Assert.Equal(["- allgemein"], two.RetryLines);
    }

    [Fact]
    public void A_text_in_one_piece_keeps_the_conditions_of_the_whole_text()
    {
        var whole = Build(new FakeStyleLedger { ChampionText = Champion });

        Assert.Same(whole, StyleConstraintsBuilder.ForPiece(whole, [], [Champion], 0));
    }

    private static StyleAttempt Attempt(int iteration) =>
        new(iteration, 1, StyleCallOutcome.Answered, Champion, [Champion], [Champion], Champion, 0,
            new StyleConstraints(null, 0, [], [], false, false, false, [], false, []), [], null, "kimi", null, null, 1);
}
