using Geef.Atelier.Core.Configuration;
using Geef.Atelier.Core.Domain.Checks;
using Geef.Atelier.Core.Domain.Review;
using Geef.Atelier.Core.Domain.Review.Style;

namespace Geef.Atelier.Tests.Review.Rules;

public sealed class StyleGuardTests
{
    private static StyleConstraints None { get; } = new(null, 0, [], [], false, false, false, [], false, []);

    private static IReadOnlyList<StyleViolation> Compare(string original, string edited, StyleConstraints? constraints = null) =>
        StyleGuard.Compare(new StyleSection(0, original, edited), constraints ?? None, new StylePassOptions());

    private static IEnumerable<string> Categories(string original, string edited, StyleConstraints? constraints = null) =>
        Compare(original, edited, constraints).Select(v => v.Category).Distinct();

    [Theory]
    [InlineData("In den vergangenen 6 Jahren habe ich viel gelernt.", "Seit sechs Jahren lerne ich viel.")]
    [InlineData("Wir haben 1.000 Plätze und 38 000 Fächer.", "Wir haben 1000 Plätze und 38.000 Fächer.")]
    [InlineData("The grant is 48,000 pounds.", "The grant is 48000 pounds.")]
    [InlineData("Der Anteil liegt bei 2,4 Prozent.", "Der Anteil liegt bei 2,40 %.")]
    [InlineData("Start ist am 3.5.2026.", "Start ist am 3. Mai 2026.")]
    [InlineData("Frist: 2026-05-03.", "Die Frist endet am 3. May 2026.")]
    [InlineData("Wir beginnen um 10 Uhr.", "Wir beginnen um 10:00 Uhr.")]
    [InlineData("Einlass ist um 14.30 Uhr.", "Einlass ist um 14:30 Uhr.")]
    [InlineData("Im 1. Quartal stieg der Umsatz.", "Im ersten Quartal stieg der Umsatz.")]
    [InlineData("There was one rollback in the 3 months.", "There was a single rollback in the three months.")]
    [InlineData("Beide Wege kosten 2 Tage.", "Beide Wege kosten zwei Tage.")]
    [InlineData("Das ist eine sechsjährige Laufzeit.", "Die Laufzeit beträgt 6 Jahre.")]
    [InlineData("1. Öffnen Sie die Datei.\n2. Speichern Sie.", "Öffnen Sie die Datei und speichern Sie.")]
    [InlineData("## 1. Voraussetzungen\n\nPrüfen Sie den Platz.", "## Voraussetzungen\n\nPrüfen Sie den Platz.")]
    [InlineData("## Ausblick 2027\n\nWir planen weiter.", "Wir planen weiter.")]
    [InlineData("May I add that it may rain on Monday.", "It may rain on Monday.")]
    [InlineData("Schicken Sie uns Ihre Unterlagen. Das gilt außer Acht gelassen nie.", "Schicken Sie uns Ihre Unterlagen.")]
    public void The_same_figure_in_another_form_is_no_violation(string original, string edited) =>
        Assert.Empty(Compare(original, edited));

    [Theory]
    [InlineData("Die Miete steigt auf 775 Euro.", "Die Miete steigt auf 757 Euro.")]
    [InlineData("Wir beginnen um 10 Uhr.", "Wir beginnen um 10:30 Uhr.")]
    [InlineData("Start ist am 3. Mai 2026.", "Start ist am 3. Mai.")]
    [InlineData("Start ist am 3. Mai.", "Start ist am 4. Mai.")]
    [InlineData("Wir liefern in drei Tagen.", "Wir liefern bald.")]
    [InlineData("Wir liefern bald.", "Wir liefern in 3 Tagen.")]
    [InlineData("Im 2. Quartal wird geliefert.", "Im dritten Quartal wird geliefert.")]
    public void A_changed_lost_or_new_figure_is_a_violation(string original, string edited) =>
        Assert.Contains(StyleViolationCategories.Number, Categories(original, edited));

    [Fact]
    public void The_lost_and_the_new_value_stand_in_their_fields()
    {
        var violations = Compare("Das kostet 775 Euro.", "Das kostet 757 Euro.");

        Assert.Equal(("775 Euro", null), (violations[0].Original, violations[0].Found));
        Assert.Equal((null, "757 Euro"), (violations[1].Original, violations[1].Found));
    }

    [Theory]
    [InlineData("Wir treffen uns am Dienstag.", "Wir treffen uns bald.", true)]
    [InlineData("Geöffnet dienstags bis samstags.", "Geöffnet von Dienstag bis Samstag.", false)]
    [InlineData("Die Frist endet im März.", "Die Frist endet bald.", true)]
    [InlineData("We meet on Monday.", "Monday is when we meet.", false)]
    [InlineData("March ahead. We open in June.", "We open in June.", false)]
    public void Months_and_weekdays_have_to_stay(string original, string edited, bool violation) =>
        Assert.Equal(violation, Categories(original, edited).Contains(StyleViolationCategories.DateWord));

    [Theory]
    [InlineData("Siehe https://example.org/a.", "Siehe unsere Seite.", StyleViolationCategories.Link)]
    [InlineData("Siehe [Hilfe](/hilfe).", "Siehe [Hilfe](/help).", StyleViolationCategories.Link)]
    [InlineData("Schreiben Sie an tom@example.org.", "Schreiben Sie an tom@example.com.", StyleViolationCategories.Email)]
    [InlineData("Raum [Raumnummer] ist reserviert.", "Der Raum ist reserviert.", StyleViolationCategories.Placeholder)]
    [InlineData("Hallo {{vorname}}.", "Hallo.", StyleViolationCategories.Placeholder)]
    [InlineData("```\nrestic init\n```", "```\nrestic init --quiet\n```", StyleViolationCategories.Code)]
    [InlineData("Starten Sie den Dienst neu.", "Starten Sie den Dienst mit `systemctl` neu.", StyleViolationCategories.Code)]
    [InlineData("Die Datei `app.json` ändern.", "Die Datei ändern.", StyleViolationCategories.Code)]
    public void Addresses_placeholders_and_code_stay(string original, string edited, string category) =>
        Assert.Contains(category, Categories(original, edited));

    [Fact]
    public void A_link_may_get_another_link_text_and_inline_code_kept_in_a_block_may_go()
    {
        Assert.Empty(Compare("Die [lange Anleitung](https://example.org/a) hilft.", "[Anleitung](https://example.org/a) hilft."));
        Assert.Empty(Compare("Mit `restic init` legen Sie an.\n\n```\nrestic init\n```", "So legen Sie an.\n\n```\nrestic init\n```"));
    }

    [Theory]
    [InlineData("Er sagte: „Wir schaffen das.“", "Er ist zuversichtlich.", true)]
    [InlineData("Weber meint, „die Zeit läuft“.", "Weber drängt.", true)]
    [InlineData("Das Team schreibt von \"einem harten Start in die neue Woche\".", "Der Start war hart.", true)]
    [InlineData("Wir leben in einer „Welt voller Wunder“.", "Vieles ist erstaunlich.", false)]
    [InlineData("Das Motto „höher, schneller, weiter“ ist überholt.", "Mehr Tempo ist nicht das Ziel.", false)]
    [InlineData("Er sagte: „Wir schaffen das.“", "Er sagte: \"Wir schaffen das\" und ging.", false)]
    [InlineData("Eine Wand von 5\" Dicke und 7\" Höhe steht dort.", "Dort steht eine Wand, 5\" dick und 7\" hoch.", false)]
    [InlineData("> Die Lieferung erfolgt frei Haus.\n\nDas ist gut.", "Die Lieferung ist kostenlos.", true)]
    public void Quotations_from_five_words_or_with_a_speaker_stay_word_for_word(string original, string edited, bool violation) =>
        Assert.Equal(violation, Categories(original, edited).Contains(StyleViolationCategories.Quotation));

    [Fact]
    public void Headings_count_only_when_the_structure_is_fixed()
    {
        const string original = "## Ziele\n\nWir wachsen.\n\n## Fazit\n\nGut.";
        const string edited = "## Ziele\n\nWir wachsen. Gut.";

        Assert.Empty(Compare(original, edited));
        Assert.Contains(StyleViolationCategories.Heading, Categories(original, edited, None with { StructureFixed = true }));
        Assert.Equal(1, StyleGuard.RemovedHeadings(original, edited));
        Assert.Equal(0, StyleGuard.RemovedHeadings(original, original.Replace("## Ziele", "## **Ziele**")));
    }

    [Theory]
    [InlineData("Seit Mai gilt: Die Praxis behandelt heute rund vierzig Prozent mehr Kinder als früher.", false)]
    [InlineData("Die Praxis behandelt rund vierzig Prozent mehr Kinder als früher.", true)]
    [InlineData("Die Praxis versorgt deutlich mehr Kinder.", false)]
    [InlineData("Die Praxis behandelt heute rund vierzig Prozent mehr Kinder als im Vorjahr und wächst.", true)]
    public void A_protected_passage_stays_word_for_word_or_goes(string edited, bool violation)
    {
        const string original = "Die Praxis behandelt heute rund vierzig Prozent mehr Kinder als früher und wächst.";
        var constraints = None with { KeepOrDrop = ["Die Praxis behandelt heute rund vierzig Prozent mehr Kinder als früher"] };

        Assert.Equal(violation, Categories(original, edited, constraints).Contains(StyleViolationCategories.KeepVerbatim));
    }

    [Fact]
    public void Required_words_language_and_typography_are_kept()
    {
        var terms = None with { RequiredTerms = ["Frühbucher"] };
        Assert.Contains(StyleViolationCategories.RequiredTerm, Categories("Für Frühbucherinnen gilt es.", "Es gilt.", terms));

        const string german = "Wir sind für Sie da und das ist nicht nur ein Satz, sondern auch die Haltung, mit der wir auf Sie zugehen.";
        const string english = "We are here for you and this is not just a line but the way we want to work with all of you from now on.";
        Assert.Contains(StyleViolationCategories.Language, Categories(german, english));
        Assert.Equal("Sprache Deutsch", Compare(german, english).First(v => v.Category == StyleViolationCategories.Language).Original);
        Assert.DoesNotContain(StyleViolationCategories.Language, Categories("Kurz und gut.", "Short."));

        var notGerman = None with { NotGerman = true };
        Assert.Contains(StyleViolationCategories.Typography, Categories("Option \"yes\" - gladly.", "Option “yes” — gladly.", notGerman));
        Assert.Empty(Compare("Option \"yes\" - gladly.", "Gladly agreed.", notGerman));
    }

    [Fact]
    public void Only_a_cut_below_a_quarter_of_the_words_is_too_much_unless_a_length_is_asked()
    {
        var original = ReviewRuleTestData.Words(100);

        Assert.Empty(Compare(original, ReviewRuleTestData.Words(30)));
        Assert.Contains(StyleViolationCategories.Shrink, Categories(original, ReviewRuleTestData.Words(20)));
        var length = None with { Length = new LengthConstraint(LengthUnit.Words, null, 20, "q", LengthKind.AtMost) };
        Assert.Empty(Compare(original, ReviewRuleTestData.Words(20), length));
        Assert.Empty(Compare(ReviewRuleTestData.Words(20), "Wort."));
    }

    [Fact]
    public void A_section_may_grow_only_a_little()
    {
        var original = ReviewRuleTestData.Words(100);

        Assert.Empty(Compare(original, original + " " + ReviewRuleTestData.Words(10)));
        Assert.Contains(StyleViolationCategories.Growth, Categories(original, original + " " + ReviewRuleTestData.Words(40)));
    }

    [Theory]
    [InlineData("Text.", "Text.\n\n<auflagen>")]
    [InlineData("Das <text> bleibt.", "Das bleibt.")]
    [InlineData("Hallo.", "Befund:\nHallo.")]
    [InlineData("Hallo.", "Diese Auflagen gelten zusätzlich. Hallo.")]
    public void Marks_of_the_request_and_remains_of_the_prompt_are_violations(string original, string edited) =>
        Assert.Contains(StyleViolationCategories.Envelope, Categories(original, edited));

    [Fact]
    public void A_repetition_may_go_when_another_section_keeps_it_before_and_after()
    {
        const string original = "## A\n\nWir sparen 40 Prozent seit Mai.\n\n## B\n\nNochmals: 40 Prozent seit Mai.";
        const string edited = "## A\n\nWir sparen 40 Prozent seit Mai.\n\n## B\n\nDas zählt.";
        var sections = StyleSplitter.Sections([original], [edited]);

        Assert.All(sections, s => Assert.Empty(StyleGuard.Compare(s, None, new StylePassOptions())));
        Assert.NotEmpty(Compare(sections[1].Original, sections[1].Edited));
    }

    [Fact]
    public void A_figure_that_only_moved_to_another_section_is_still_a_violation()
    {
        const string original = "## A\n\nWir sparen viel.\n\n## B\n\nEs sind 40 Prozent.";
        const string edited = "## A\n\nWir sparen 40 Prozent.\n\n## B\n\nDas zählt.";

        var violations = StyleSplitter.Sections([original], [edited])
            .SelectMany(s => StyleGuard.Compare(s, None, new StylePassOptions())).ToList();

        Assert.Equal([0, 1], violations.Where(v => v.Category == StyleViolationCategories.Number).Select(v => v.Section).Order());
    }

    [Fact]
    public void Reverted_sections_get_their_original_back()
    {
        var sections = new[] { new StyleSection(0, "A alt.", "A neu."), new StyleSection(1, "B alt.", ""), new StyleSection(2, "C alt.", "C neu.") };

        Assert.Equal("A neu.\n\nC alt.", StyleGuard.Assemble(sections, new HashSet<int> { 2 }));
        Assert.Equal("A neu.\n\nB alt.\n\nC neu.", StyleGuard.Assemble(sections, new HashSet<int> { 1 }));
    }

    [Fact]
    public void The_assembled_text_must_pass_every_check_the_best_version_passes()
    {
        var constraints = OrderConstraints.None with
        {
            Length = new LengthConstraint(LengthUnit.Words, 50, null, "mindestens 50 Wörter", LengthKind.AtLeast),
            RequiredTerms = [new TermRule("Parkplatz", "erwähne den Parkplatz")],
        };
        var champion = ReviewRuleTestData.Words(55) + " Parkplatz";

        var violations = StyleGuard.CheckWhole(champion, ReviewRuleTestData.Words(40), constraints, false, null);

        Assert.All(violations, v => Assert.Equal((StyleViolationCategories.CheckRegression, StyleViolation.WholeText), (v.Category, v.Section)));
        Assert.Equal(["Länge des ganzen Textes: mindestens 50 Wörter", "erwähne den Parkplatz"], violations.Select(v => v.Original));
        Assert.Equal(["40 Wörter", null], violations.Select(v => v.Found));
        Assert.Empty(StyleGuard.CheckWhole(ReviewRuleTestData.Words(10), ReviewRuleTestData.Words(8), constraints, false, null));
    }

    [Theory]
    [InlineData(LengthKind.Range, 250, 320, 262, 247, "Länge des ganzen Textes: mindestens 250 und höchstens 320 Wörter")]
    [InlineData(LengthKind.Range, 250, 320, 262, 250, null)]
    [InlineData(LengthKind.Range, 250, 320, 318, 321, "Länge des ganzen Textes: mindestens 250 und höchstens 320 Wörter")]
    [InlineData(LengthKind.AtLeast, 250, null, 250, 249, "Länge des ganzen Textes: mindestens 250 Wörter")]
    [InlineData(LengthKind.AtMost, null, 200, 198, 201, "Länge des ganzen Textes: höchstens 200 Wörter")]
    [InlineData(LengthKind.FixedBand, 220, 314, 230, 219, "Länge des ganzen Textes: mindestens 220 und höchstens 314 Wörter")]
    [InlineData(LengthKind.Range, 250, 320, 247, 247, null)]
    [InlineData(LengthKind.Range, 250, 320, 247, 249, null)]
    [InlineData(LengthKind.Range, 250, 320, 247, 246, "Länge des ganzen Textes: mindestens 247 und höchstens 320 Wörter")]
    [InlineData(LengthKind.AtMost, null, 200, 203, 204, "Länge des ganzen Textes: höchstens 203 Wörter")]
    [InlineData(LengthKind.AtMost, null, 200, 203, 202, null)]
    [InlineData(LengthKind.About, 300, 300, 300, 260, null)]
    [InlineData(LengthKind.Stated, 300, 300, 300, 270, null)]
    [InlineData(LengthKind.Range, 300, 300, 300, 290, null)]
    public void A_stated_limit_the_checked_text_keeps_holds_word_for_word_after_the_style_edit(
        LengthKind kind, int? min, int? max, int checkedWords, int editedWords, string? expected)
    {
        var length = new LengthConstraint(LengthUnit.Words, min, max, "q", kind);
        var asked = OrderConstraints.None with { Length = length };

        foreach (var violations in new[]
        {
            StyleGuard.CheckWhole(ReviewRuleTestData.Words(checkedWords), ReviewRuleTestData.Words(editedWords), asked, false, null),
            StyleGuard.CheckWhole(ReviewRuleTestData.Words(checkedWords), ReviewRuleTestData.Words(editedWords), OrderConstraints.None, false,
                new DerivedLength(length, "assumed", "q")),
        })
        {
            if (expected is null)
                Assert.Empty(violations);
            else
                Assert.Equal((StyleViolationCategories.CheckRegression, expected, $"{editedWords} Wörter", StyleViolation.WholeText),
                    Assert.Single(violations) is var v ? (v.Category, v.Original!, v.Found!, v.Section) : default);
        }
    }

    [Fact]
    public void An_edit_far_below_the_limit_reports_the_length_once_and_a_checked_text_far_outside_it_is_left_to_the_check()
    {
        var asked = OrderConstraints.None with { Length = new LengthConstraint(LengthUnit.Words, 250, 320, "250 bis 320 Wörter") };

        Assert.Single(StyleGuard.CheckWhole(ReviewRuleTestData.Words(262), ReviewRuleTestData.Words(100), asked, false, null));
        Assert.Empty(StyleGuard.CheckWhole(ReviewRuleTestData.Words(150), ReviewRuleTestData.Words(140), asked, false, null));
    }

    [Fact]
    public void Whole_text_violations_are_readable_without_a_quote_of_the_request()
    {
        var derived = new DerivedLength(new LengthConstraint(LengthUnit.Words, 3, 8, "kurz bitte"), "as stated, with 5 % tolerance", "kurz bitte");

        var violations = StyleGuard.CheckWhole("Alles ist gut so.", "Gerne:\n22 + 31 + 19 = 90", OrderConstraints.None, false, derived);

        Assert.Contains(violations, v => v.Original == "Der Text beginnt ohne Vorbemerkung an den Leser");
        Assert.Contains(violations, v => v.Original == "Die Rechnungen im Text stimmen" && v.Found!.Contains("22 + 31"));
        Assert.DoesNotContain(violations, v => v.Original is "preamble" or "arithmetic");
    }

    [Fact]
    public void Many_lost_figures_in_a_text_with_many_sections_are_checked_quickly()
    {
        var table = string.Join('\n', Enumerable.Range(0, 800).Select(i => $"| Posten {i} | {100_000 + i} Euro |"));
        var original = string.Join("\n\n", Enumerable.Range(1, 60).Select(i => $"## Teil {i}\n\nIm Haus {i} wohnen Menschen."))
            + "\n\n## Tabelle\n\n" + table;
        var edited = original.Replace(table, "Die Posten stehen im Anhang.");
        var sections = StyleSplitter.Sections([original], [edited]);
        var watch = System.Diagnostics.Stopwatch.StartNew();

        var violations = sections.SelectMany(s => StyleGuard.Compare(s, None, new StylePassOptions())).ToList();

        Assert.Contains(violations, v => v.Category == StyleViolationCategories.Number);
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(20), watch.Elapsed.ToString());
    }

    [Theory]
    [InlineData("a@")]
    [InlineData("1.")]
    [InlineData("„")]
    [InlineData("`")]
    [InlineData("[")]
    [InlineData("](")]
    [InlineData("https://")]
    [InlineData("1 000 ")]
    [InlineData("3. Mai ")]
    public void Hostile_input_is_checked_in_bounded_time(string unit)
    {
        var original = string.Concat(Enumerable.Repeat(unit, 40_000 / unit.Length));
        var watch = System.Diagnostics.Stopwatch.StartNew();

        Compare(original, original + " Ende.");

        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(20), watch.Elapsed.ToString());
    }

    [Fact]
    public void A_long_text_in_many_sections_is_checked_quickly()
    {
        var original = string.Join("\n\n", Enumerable.Range(1, 40)
            .Select(i => $"## Teil {i}\n\n" + string.Join(' ', Enumerable.Repeat($"Im Mai {2000 + i} kamen {i * 7} Gäste ins Haus.", 30))));
        var edited = original.Replace("ins Haus", "zu uns").Replace("Im Mai 2007", "Im Juni 2007");
        var watch = System.Diagnostics.Stopwatch.StartNew();

        var violations = StyleSplitter.Sections([original], [edited])
            .SelectMany(s => StyleGuard.Compare(s, None, new StylePassOptions())).ToList();

        Assert.NotEmpty(violations);
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(20), watch.Elapsed.ToString());
    }
}
