using System.Diagnostics;
using Geef.Atelier.Core.Domain.Review;

namespace Geef.Atelier.Tests.Review.Rules;

public sealed class QuoteMatcherTests
{
    private const string Text =
        "# Einladung zum Sommerfest\n\n"
        + "Liebe Nachbarinnen, unser **Sommerfest** findet am _Samstag, den 12. Juni 2027_, im Innenhof statt.\n\n"
        + "> Wir bitten um eine Zusage bis zum 1. Juni.\n\n"
        + "- Getränke stellt der `Verein` bereit.\n"
        + "- Salate und Kuchen bringt bitte jede Familie selbst mit.\n\n"
        + "Die [Anmeldeliste](https://example.org/liste) hängt im Treppenhaus – „bitte leserlich schreiben“, sagt Frau Okafor.";

    [Theory]
    [InlineData("unser Sommerfest findet am Samstag, den 12. Juni 2027, im Innenhof statt.")]
    [InlineData("unser **Sommerfest** findet am *Samstag*, den 12. Juni 2027")]
    [InlineData("Wir bitten um eine Zusage bis zum 1. Juni.")]
    [InlineData("> Wir bitten um eine Zusage")]
    [InlineData("Getränke stellt der Verein bereit.")]
    [InlineData("- Salate und Kuchen bringt bitte jede Familie selbst mit.")]
    [InlineData("Die Anmeldeliste hängt im Treppenhaus")]
    [InlineData("Einladung zum Sommerfest")]
    [InlineData("\"bitte leserlich schreiben\", sagt Frau Okafor")]
    [InlineData("»bitte leserlich schreiben«, sagt Frau Okafor")]
    [InlineData("hängt im Treppenhaus - \"bitte leserlich schreiben\"")]
    public void Finds_quotes_across_markup_and_typography(string quote)
    {
        var hit = QuoteMatcher.Locate(Text, quote);

        Assert.True(hit.Found, quote);
        Assert.True(hit.Exact, quote);
        Assert.Contains(hit.Excerpt!.Split(' ')[^1].Trim('.', ',', '"', '»', '«', '*', '_'), Text);
        Assert.True(QuoteMatcher.Locate(Text, hit.Excerpt).Exact, "the excerpt is found again: " + hit.Excerpt);
    }

    private const string Speech =
        "Die Stadt hat davon 30.000 Euro als Zuschuss gegeben. Dafür danke ich der Stadt sehr.\n\n"
        + "Von unseren Mitgliedern kamen 12.500 Euro als Spenden zusammen.\n\nLicht an!";

    [Theory]
    [InlineData("Die Stadt hat davon 30.000 Euro als Zuschuss gegeben. Von unseren Mitgliedern kamen 12.500 Euro als Spenden zusammen.")]
    [InlineData("Von unseren Mitgliedern kamen 12.500 Euro als Spenden zusammen. Die Stadt hat davon 30.000 Euro als Zuschuss gegeben.")]
    [InlineData("\"Die Stadt hat davon 30.000 Euro als Zuschuss gegeben.\"\nVon unseren Mitgliedern kamen 12.500 Euro als Spenden zusammen.")]
    public void A_proof_may_join_whole_sentences_from_different_places(string quote)
    {
        var hit = QuoteMatcher.LocateEvidence(Speech, quote);

        Assert.True(hit.Found, quote);
        Assert.False(hit.Exact);
        Assert.Contains("30.000 Euro als Zuschuss gegeben. … Von unseren", hit.Excerpt);
        Assert.False(QuoteMatcher.Locate(Speech, quote).Found, "only a proof may join sentences");
    }

    [Theory]
    [InlineData("Die Stadt hat davon 30.000 Euro als Zuschuss gegeben. Von unseren Mitgliedern kamen 15.000 Euro als Spenden zusammen.")]
    [InlineData("Die Stadt hat davon 30.000 Euro als Zuschuss gegeben. Außerdem half der Landkreis mit einem Zuschuss.")]
    [InlineData("Von unseren Mitgliedern kamen 12.500 Euro als Spenden zusammen. Dafür danke ich der Stadt.")]
    [InlineData("Davon 30.000 Euro als Zuschuss gegeben. Von unseren Mitgliedern kamen 12.500 Euro als Spenden zusammen.")]
    [InlineData("Die Stadt hat davon 30.000 Euro als Zuschuss. Von unseren Mitgliedern kamen 12.500 Euro als Spenden zusammen.")]
    public void A_proof_with_one_sentence_the_text_does_not_hold_whole_is_not_found(string quote) =>
        Assert.False(QuoteMatcher.LocateEvidence(Speech, quote).Found, quote);

    [Theory]
    [InlineData("Das Abo kostet ca. 500 Euro pro Jahr.")]
    [InlineData("Die Rede dauert max. 100 Wörter lang.")]
    [InlineData("Wir treffen uns am 1. Juni im Hof.")]
    [InlineData("Bitte bringt z. B. Kuchen für alle mit.")]
    [InlineData("Fragen beantwortet Ihnen Dr. Maier gern persönlich.")]
    public void A_proof_is_never_spliced_at_an_abbreviation_or_a_number(string quote)
    {
        const string text =
            "Das Abo kostet ca. 300 Euro pro Monat. Ein Kurs kostet 500 Euro pro Jahr.\n\n"
            + "Die Rede dauert max. 3 Minuten. Der Brief hat 100 Wörter lang zu sein.\n\n"
            + "Wir treffen uns am 1. Mai oben im alten Rathaus der Stadt. Juni im Hof ist es schöner.\n\n"
            + "Bitte bringt z. B. Salat mit. B. Kuchen für alle mit Sahne gibt es auch.\n\n"
            + "Fragen beantwortet Ihnen Dr. Weber. Maier gern persönlich erreicht ihr nie.";

        Assert.False(QuoteMatcher.LocateEvidence(text, quote).Found, quote);
    }

    [Fact]
    public void Takes_the_excerpt_word_for_word_from_the_text()
    {
        var hit = QuoteMatcher.Locate(Text, "unser Sommerfest findet am Samstag");

        Assert.Equal("unser **Sommerfest** findet am _Samstag", hit.Excerpt);
        Assert.Equal(1, hit.ParagraphIndex);
    }

    [Fact]
    public void Keeps_a_link_whole_in_the_excerpt()
    {
        var hit = QuoteMatcher.Locate(Text, "Anmeldeliste hängt im Treppenhaus");

        Assert.StartsWith("[Anmeldeliste](https://example.org/liste)", hit.Excerpt);
        Assert.True(QuoteMatcher.Locate(Text, hit.Excerpt).Exact);
    }

    [Theory]
    [InlineData("unser Sommerfest findet … im Innenhof statt")]
    [InlineData("unser Sommerfest findet [...] im Innenhof statt")]
    [InlineData("unser Sommerfest findet [… ] im Innenhof statt")]
    [InlineData("Wir bitten um eine Zusage ... Salate und Kuchen bringt bitte jede Familie")]
    public void Finds_the_parts_of_an_elided_quote_in_order(string quote)
    {
        var hit = QuoteMatcher.Locate(Text, quote);

        Assert.True(hit.Found, quote);
        Assert.True(QuoteMatcher.Locate(Text, hit.Excerpt).Found, hit.Excerpt);
    }

    [Theory]
    [InlineData("im Innenhof statt … unser Sommerfest findet")]
    [InlineData("unser Sommerfest findet … am Rathausplatz statt")]
    [InlineData("wir … uns")]
    public void Rejects_elided_quotes_out_of_order_or_without_a_long_part(string quote) =>
        Assert.False(QuoteMatcher.Locate(Text, quote).Found);

    [Theory]
    [InlineData("Getränke stellt der Verein bereit…")]
    [InlineData("...Salate und Kuchen bringt bitte jede Familie")]
    public void Treats_an_ellipsis_at_the_edge_as_a_shortened_quote(string quote) =>
        Assert.True(QuoteMatcher.Locate(Text, quote).Exact);

    [Fact]
    public void Finds_an_ellipsis_that_is_part_of_the_text()
    {
        const string text = "Na ja... das sehen wir dann morgen.";

        Assert.True(QuoteMatcher.Locate(text, "Na ja… das sehen wir dann").Exact);
    }

    [Theory]
    [InlineData("12. Juni", true)]
    [InlineData("Sommerfest", true)]
    [InlineData("Sommer", false)]
    [InlineData("2. Juni", false)]
    [InlineData("202", false)]
    public void Short_quotes_count_only_as_whole_words(string quote, bool found) =>
        Assert.Equal(found, QuoteMatcher.Locate(Text, quote).Found);

    [Theory]
    [InlineData("Der Beitrag steigt auf 15 Euro pro Kind.", "5 Euro pro Kind")]
    [InlineData("Der Beitrag steigt auf 1.250 Euro im Jahr.", "250 Euro im Jahr")]
    [InlineData("Wir rechnen mit 2,5 Stunden Aufwand.", "5 Stunden Aufwand")]
    public void A_quote_that_starts_inside_a_number_is_never_exact(string text, string quote) =>
        Assert.False(QuoteMatcher.Locate(text, quote).Exact);

    [Fact]
    public void A_date_at_the_start_of_a_line_is_not_a_list_number()
    {
        const string text = "3. Mai ist der erste Termin für alle.";

        Assert.False(QuoteMatcher.Locate(text, "4. Mai ist der erste Termin für alle.").Exact);
        Assert.True(QuoteMatcher.Locate(text, "3. Mai ist der erste Termin").Exact);
    }

    [Fact]
    public void Numbered_list_marks_may_be_left_out_across_items()
    {
        const string text = "1. Öffnen Sie die Datei.\n2. Tragen Sie den Wert ein.\n3. Starten Sie neu.";

        Assert.True(QuoteMatcher.Locate(text, "Öffnen Sie die Datei. Tragen Sie den Wert ein.").Exact);
        Assert.True(QuoteMatcher.Locate(text, "2. Tragen Sie den Wert ein.").Exact);
    }

    [Fact]
    public void A_slightly_changed_quote_is_found_approximately_and_replaced_by_the_passage_of_the_text()
    {
        var hit = QuoteMatcher.Locate(Text, "Salate und Kuchen bringt bitte jede einzelne Familie selbst mit");

        Assert.True(hit.Found);
        Assert.False(hit.Exact);
        Assert.Equal("Salate und Kuchen bringt bitte jede Familie selbst mit", hit.Excerpt!.TrimEnd('.'));
        Assert.Equal(3, hit.ParagraphIndex);
    }

    [Theory]
    [InlineData("The harbour office charges 45 euros for every mooring in the northern basin each calendar month", true)]
    [InlineData("The harbour office charges 45 euros for each mooring in the northern basin each calendar month", true)]
    [InlineData("The harbour office charges 54 euros for each mooring in the northern basin each calendar month", false)]
    [InlineData("The harbour office charges euros for each mooring in the northern basin every single calendar month", false)]
    [InlineData("The harbour office charges 45 euros for each 2 moorings in the northern basin each calendar month", false)]
    public void An_approximate_match_needs_the_same_figures_as_the_passage(string quote, bool found)
    {
        const string text = "The harbour office charges 45 euros for every mooring in the northern basin each calendar month.";

        Assert.Equal(found, QuoteMatcher.Locate(text, quote).Found);
    }

    [Fact]
    public void An_invented_quote_is_not_found() =>
        Assert.False(QuoteMatcher.Locate(Text, "Bei Regen findet das Fest im großen Saal der Schule statt").Found);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("…")]
    [InlineData("-- \"\" **")]
    public void A_blank_or_empty_quote_is_never_found(string? quote) => Assert.False(QuoteMatcher.Locate(Text, quote).Found);

    [Fact]
    public void Finds_a_quote_whose_angle_bracket_was_defused_in_the_prompt() =>
        Assert.True(QuoteMatcher.Locate("Das Beispiel <name> bleibt in der Vorlage.", "Das Beispiel ‹name> bleibt in der Vorlage").Exact);

    [Fact]
    public void Strips_inline_markup_and_line_marks() =>
        Assert.Equal("Titel\nEin Wort und ein Link.\nPunkt",
            QuoteMatcher.StripInlineMarkup("## Titel\n> Ein **Wort** und ein [Link](https://example.org).\n- Punkt"));

    [Fact]
    public void Paragraph_index_counts_blocks_between_blank_lines() =>
        Assert.Equal(4, QuoteMatcher.Locate(Text, "sagt Frau Okafor").ParagraphIndex);

    [Fact]
    public void Long_and_hostile_input_stays_fast()
    {
        var text = string.Join("\n\n", Enumerable.Range(0, 3_000).Select(i => $"Absatz {i}: Die Lieferung erfolgt wie besprochen und ohne Aufpreis."))
            + "\n\n" + new string('[', 20_000) + new string('*', 20_000) + new string('a', 100_000);
        var watch = Stopwatch.StartNew();

        for (var i = 0; i < 20; i++)
        {
            Assert.False(QuoteMatcher.Locate(text, new string('a', 4_000) + "b").Found);
            Assert.False(QuoteMatcher.Locate(text, new string('x', 100_000)).Found);
            Assert.False(QuoteMatcher.Locate(text, string.Join(" … ", Enumerable.Repeat("gibt es hier nicht", 100))).Found);
            Assert.True(QuoteMatcher.Locate(text, "Absatz 2999: Die Lieferung erfolgt wie besprochen").Found);
        }
        QuoteMatcher.Locate(text, string.Join(' ', Enumerable.Repeat("Die Lieferung erfolgt anders", 30)));

        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(30), watch.Elapsed.ToString());
    }

    [Fact]
    public void Time_grows_about_linearly_with_the_text() =>
        ScalingAssert.GrowsAboutLinearly(percent =>
        {
            var text = string.Join("\n\n", Enumerable.Range(0, 120 * percent)
                .Select(i => $"Absatz {i}: Wir **liefern** die [Ware](https://example.org/{i}) am Montag."));
            var quote = "dieses Zitat steht ganz sicher nirgends im Text";
            return () =>
            {
                for (var i = 0; i < 3; i++)
                    QuoteMatcher.Locate(new string(text), quote);
            };
        });
}
