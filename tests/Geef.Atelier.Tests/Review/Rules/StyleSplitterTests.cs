using Geef.Atelier.Core.Configuration;
using Geef.Atelier.Core.Domain.Review.Style;

namespace Geef.Atelier.Tests.Review.Rules;

public sealed class StyleSplitterTests
{
    private static StylePassOptions Limit(int chars) => new() { SplitAboveChars = chars };

    private static string Paragraph(string name) => $"{name}: " + string.Join(' ', Enumerable.Repeat("Lager", 12)) + ".";

    private static string Rejoined(IReadOnlyList<string> pieces) => string.Join(StyleSplitter.PieceSeparator, pieces);

    [Fact]
    public void A_short_text_is_one_piece() => Assert.Equal(["Kurz."], StyleSplitter.Pieces("Kurz.", new StylePassOptions()));

    [Fact]
    public void A_long_text_is_cut_at_headings_of_the_top_level_only()
    {
        var text = $"# Eins\n\n{Paragraph("A")}\n\n## Unter\n\n{Paragraph("B")}\n\n# Zwei\n\n{Paragraph("C")}";

        var pieces = StyleSplitter.Pieces(text, Limit(200));

        Assert.Equal(2, pieces.Count);
        Assert.StartsWith("# Zwei", pieces[1]);
        Assert.Equal(text, Rejoined(pieces));
    }

    [Fact]
    public void A_part_that_stays_too_long_is_cut_between_paragraphs_but_code_and_tables_stay_whole()
    {
        var code = "```\n" + string.Join("\n\n", Enumerable.Repeat("befehl --mit leerzeile", 20)) + "\n```";
        var table = string.Join('\n', Enumerable.Range(0, 20).Select(i => $"| Zeile {i} | {i * 3} |"));
        var text = $"{Paragraph("A")}\n\n{code}\n\n{table}\n\n{Paragraph("B")}\n\n{Paragraph("C")}";

        var pieces = StyleSplitter.Pieces(text, Limit(150));

        Assert.Contains(code, pieces);
        Assert.Contains(table, pieces);
        Assert.Equal(text, Rejoined(pieces));
    }

    [Fact]
    public void A_text_without_any_cut_stays_one_piece()
    {
        var text = new string('a', 500);

        Assert.Equal([text], StyleSplitter.Pieces(text, Limit(100)));
    }

    [Fact]
    public void Sections_follow_the_common_headings_of_the_top_level()
    {
        const string original = "Vorspann.\n\n## A\n\nEins.\n\n### Tief\n\nZwei.\n\n## B\n\nDrei.\n\n## C\n\nVier.";
        const string edited = "Vorspann.\n\n## A\n\nEins neu.\n\n## Beh umbenannt\n\nDrei.\n\n## C\n\nVier.";

        var sections = StyleSplitter.Sections([original], [edited]);

        Assert.Equal([0, 1, 2], sections.Select(s => s.Index));
        Assert.Equal("Vorspann.", sections[0].Original);
        Assert.StartsWith("## A", sections[1].Original);
        Assert.Contains("## B", sections[1].Original);
        Assert.Contains("## Beh umbenannt", sections[1].Edited);
        Assert.Equal("## C\n\nVier.", sections[2].Edited);
    }

    [Fact]
    public void Without_common_headings_the_whole_text_is_one_section_per_piece()
    {
        var sections = StyleSplitter.Sections(["## A\n\nx.", "## B\n\ny."], ["Neu x.", "## B neu\n\ny."]);

        Assert.Equal(2, sections.Count);
        Assert.Equal("## A\n\nx.", sections[0].Original);
    }

    [Fact]
    public void Headings_inside_code_are_no_anchors()
    {
        const string text = "```\n# kein Titel\n```\n\n## A\n\nx.";

        Assert.Equal(2, StyleSplitter.Sections([text], [text]).Count);
    }

    [Fact]
    public void Pieces_and_edited_pieces_must_match() =>
        Assert.Throws<ArgumentException>(() => StyleSplitter.Sections(["a", "b"], ["a"]));

    [Fact]
    public void Splitting_grows_about_linearly() =>
        ScalingAssert.GrowsAboutLinearly(percent =>
        {
            var text = string.Join("\n\n", Enumerable.Range(0, 600 * percent).Select(i => i % 50 == 0 ? $"## Abschnitt {i}" : Paragraph("P")));
            return () => StyleSplitter.Pieces(text, Limit(40_000));
        });
}
