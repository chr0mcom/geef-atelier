using Geef.Atelier.Core.Domain.Review;
using Geef.Atelier.Core.Domain.Review.Style;
using Geef.Atelier.Core.Domain.Writing;

namespace Geef.Atelier.Tests.Review.Rules;

public sealed class DeliveredFactsTests
{
    [Fact]
    public void Met_stays_only_while_its_passage_still_stands()
    {
        CriterionVerdict[] verdicts =
        [
            new("C1", "met", "Der Termin ist am 3. Mai."),
            new("C2", "met", "Wir bringen Kuchen mit."),
            new("C3", "met", null),
            new("C4", "violated", null),
        ];

        var after = DeliveredFacts.VerdictsAfterEdit(verdicts, "Der Termin ist am **3. Mai**. Kuchen kommt von uns.");

        Assert.Equal(["met", "met_before_edit", "met", "violated"], after.Select(v => v.Verdict));
    }

    [Fact]
    public void Counts_paragraphs_outside_the_change_that_the_edit_reworded_or_dropped()
    {
        const string seed = "Eins.\n\nZwei.\n\nDrei.\n\nVier.";
        const string champion = "Eins.\n\nZwei geändert.\n\nDrei.\n\nVier.";

        Assert.Equal(0, DeliveredFacts.RewordedOutsideChange(seed, champion, champion));
        Assert.Equal(2, DeliveredFacts.RewordedOutsideChange(seed, champion, "Eins neu.\n\nZwei anders.\n\nVier."));
        Assert.Equal(0, DeliveredFacts.RewordedOutsideChange(seed, champion, "Vier.\n\nEins.\n\nZwei geändert.\n\nDrei."));
    }

    [Fact]
    public void Names_the_notes_that_refer_to_a_passage_the_delivered_text_no_longer_has()
    {
        var notes = new WriterNotes(
            ["Ich habe „herzlich willkommen“ ergänzt.", "Der Ton ist sachlich.", "„Eintritt frei“ stammt aus der Datei."],
            ["Bitte [Raumnummer] ergänzen.", "Bitte 'Anmeldung bis Juni' prüfen."], []);
        const string champion = "Herzlich willkommen. Eintritt frei. Raum [Raumnummer]. Anmeldung bis Juni.";

        var result = DeliveredFacts.NotesReferringToRemovedText(notes, champion, "Eintritt frei. Anmeldung bis Juni.");

        Assert.Equal(["Ich habe „herzlich willkommen“ ergänzt.", "Bitte [Raumnummer] ergänzen."], result);
    }
}
