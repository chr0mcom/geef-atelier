using Geef.Atelier.Application.Orders;
using Geef.Atelier.Core.Domain.Checks;
using Geef.Atelier.Core.Domain.FactCheck;
using Geef.Atelier.Core.Domain.Reports;
using Geef.Atelier.Core.Domain.Review;
using Geef.Atelier.Core.Domain.Review.Style;
using Geef.Atelier.Core.Domain.Writing;
using Geef.Atelier.Tests.Review.Rules;
using static Geef.Atelier.Tests.Orders.ReviewViewData;

namespace Geef.Atelier.Tests.Orders;

/// <summary>
/// What a person reads about the checks: a length they stated is not called an assumption, internal instructions to the writer are
/// replaced by short plain lines, reasons are plain English with singular and plural told apart, and the final edit never claims more
/// than the comparison found.
/// </summary>
public sealed class ReviewWordingTests
{
    private static string? LengthNote(LengthKind kind, int? min, int? max, string assumption)
    {
        var length = new DerivedLength(new LengthConstraint(LengthUnit.Words, min, max, "quote", kind), assumption, "quote");
        var rubric = Rubric() with { LengthAssumption = length.Describe(), Length = length };
        return OrderCheckLines.Review(Report(ReviewViewData.Review(rubric: rubric)))!.Plan!.LengthNote;
    }

    [Theory]
    [InlineData(250, 320, "Length: you asked for 250–320 words.")]
    [InlineData(200, null, "Length: you asked for at least 200 words.")]
    [InlineData(null, 1500, "Length: you asked for at most 1,500 words.")]
    public void A_length_stated_in_words_is_no_assumption_and_the_note_says_what_the_final_edit_keeps(int? min, int? max, string start)
    {
        var note = LengthNote(LengthKind.Range, min, max, "as stated, with 5 % tolerance")!;

        Assert.StartsWith(start, note, StringComparison.Ordinal);
        Assert.DoesNotContain("assum", note, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("5 % more or less is accepted", note, StringComparison.Ordinal);
        Assert.Contains("the final style edit must not take it outside your limits", note, StringComparison.Ordinal);
    }

    [Fact]
    public void A_single_figure_keeps_its_tolerance_also_after_the_final_edit()
    {
        var note = LengthNote(LengthKind.Range, 300, 300, "as stated, with 5 % tolerance")!;

        Assert.Equal("Length: you named 300 words. 5 % more or less is accepted, also after the final style edit, and a miss never blocks a text on its own.",
            note);
    }

    [Fact]
    public void A_band_worked_out_from_minutes_is_named_as_an_assumption()
    {
        var note = LengthNote(LengthKind.FixedBand, 330, 450, "at 110–150 words a minute")!;

        Assert.StartsWith("Length: taken as 330–450 words at 110–150 words a minute. This is an assumption", note, StringComparison.Ordinal);
    }

    [Fact]
    public void A_stored_report_with_only_the_sentence_keeps_it()
    {
        var rubric = Rubric() with { LengthAssumption = "taken as 330–450 words at 110–150 words a minute" };

        var note = OrderCheckLines.Review(Report(ReviewViewData.Review(rubric: rubric)))!.Plan!.LengthNote;

        Assert.EndsWith("This is an assumption, so it never blocks a text on its own.", note, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true, "Check against your request: “Wir sind die Besten.”")]
    [InlineData(false, "Not backed by your request, so to be changed: “Wir sind die Besten.”")]
    public void The_person_reads_a_short_line_where_the_writer_gets_an_instruction(bool checkPoint, string shown)
    {
        var fact = ReviewRuleTestData.Finding("F1", FindingSource.Facts, "Wir sind die Besten.",
            checkPoint ? FindingDisposition.Hint : FindingDisposition.Blocking, checkPoint: checkPoint);

        var change = Assert.Single(RevisionPlanRules.Complete(new ProposedPlan("d", [], [], [], "same"), [fact], false).Changes);

        Assert.Contains("request and the files", change.Do, StringComparison.Ordinal);
        Assert.Equal(shown, change.ForThePerson);
    }

    [Fact]
    public void A_repair_shows_short_lines_for_code_points_and_the_wording_of_a_check_as_it_is()
    {
        var length = ReviewRuleTestData.Finding("F1", FindingSource.Checks, code: DraftCheckCodes.DerivedLength,
            problem: "The text has 319 words. Extend it with content the request and the files give, without adding other facts.");
        var fact = ReviewRuleTestData.Finding("F2", FindingSource.Facts, "Er kommt jeden Tag.", checkPoint: true);
        var own = ReviewRuleTestData.Finding("F3", FindingSource.Requirements, null, FindingDisposition.Blocking, criterion: "C1",
            problem: "Der Dank an den Platzwart fehlt.");
        var result = new RecheckResult(RoundDecision.Repair, new Dictionary<string, FindingStatus>(), [length, fact, own], [], [], [])
        {
            Regressions = [length, fact, own],
        };

        var shown = RevisionPlanRules.ForRepair(result, false).Changes.Select(c => c.ForThePerson);

        Assert.Equal(["Bring the text to the requested length.", "Check against your request: “Er kommt jeden Tag.”", "Der Dank an den Platzwart fehlt."],
            shown);
    }

    [Fact]
    public void Reasons_name_checks_in_plain_words_and_tell_singular_from_plural()
    {
        var length = new DerivedLength(new LengthConstraint(LengthUnit.Words, 10, 25, "kurz"), "as stated, with 5 % tolerance", "kurz");
        const string before = "Ein kurzer Gruß an alle Gäste.\n\nBis bald im Garten.";
        var after = before + " " + ReviewRuleTestData.Words(30);
        var open = ReviewRuleTestData.Finding("F1", FindingSource.Reader, "Bis bald im Garten.");

        var result = AcceptanceRule.Decide(ReviewRuleTestData.Recheck(before, after, [open],
            beforeChecks: FindingAcceptance.Checks(before, OrderConstraints.None, false, length),
            afterChecks: FindingAcceptance.Checks(after, OrderConstraints.None, false, length)));

        Assert.Contains("The new draft does worse than the best draft so far on an automatic check: length.", result.Reasons);
        Assert.All(result.Reasons, r =>
        {
            Assert.DoesNotContain("(s)", r, StringComparison.Ordinal);
            Assert.DoesNotContain("length.derived", r, StringComparison.Ordinal);
            Assert.DoesNotContain("version", r, StringComparison.OrdinalIgnoreCase);
        });
    }

    [Fact]
    public void A_used_edit_that_left_something_out_says_so_beside_finding_no_changed_fact()
    {
        var clean = Style() with { Removed = [] };

        var without = OrderCheckLines.Review(Report(ReviewViewData.Review(style: clean)))!.StyleEdit.Lines;
        var with = OrderCheckLines.Review(Report(ReviewViewData.Review(style: Style())))!.StyleEdit.Lines;

        Assert.Contains(without, l => l.EndsWith("the comparison found no changed fact.", StringComparison.Ordinal));
        Assert.Contains(with, l => l.EndsWith("but it noticed that something the checked text says was left out.", StringComparison.Ordinal));
    }

    [Fact]
    public void Someone_else_does_not_see_the_passages_the_final_edit_removed()
    {
        var view = OrderCheckLines.Review(Report(), hideDetails: true)!;

        Assert.Empty(view.StyleEdit.Removed);
        Assert.Empty(view.StyleEdit.RemovedFacts);
    }

    [Fact]
    public void The_titles_and_marks_of_the_rounds_speak_of_drafts_and_never_of_versions()
    {
        string[] shown =
        [
            OrderCheckLines.RoundFirst, OrderCheckLines.RoundRevisionFormat, OrderCheckLines.RoundRepairFormat,
            OrderCheckLines.RoundNoNewVersion, OrderCheckLines.DeliveredMark, OrderCheckLines.DeliveredThenEditedMark,
            OrderCheckLines.OutcomeFirst, OrderCheckLines.OutcomeAccepted, OrderCheckLines.OutcomeRejected, OrderCheckLines.OutcomeRepair,
            OrderCheckLines.OutcomeUnconfirmed, OrderCheckLines.OutcomeRevisionFailed, OrderCheckLines.OutcomeNothingWritten,
            OrderCheckLines.RecheckLeadFormat, OrderCheckLines.AdvisorNoteLabel, OrderCheckLines.VersionDeliveredFormat,
        ];

        Assert.All(shown, line => Assert.DoesNotContain("version", line, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Deleting_the_About_me_details_also_cleans_the_kind_of_text_and_the_quote_of_the_length()
    {
        const string profile = "Ich leite den Gartenverein Sonnenhang seit vielen Jahren und schreibe immer kurz.";
        const string quote = "schreibe immer kurz";
        var length = new DerivedLength(new LengthConstraint(LengthUnit.Words, 100, 200, quote), "as stated, with 5 % tolerance", quote);
        var rubric = Rubric() with { LektoratTextsorte = "Rundbrief Gartenverein", Length = length };

        var cleaned = ProfileCopies.WithoutProfile(Report(ReviewViewData.Review(rubric: rubric)), profile).Review!.Rubric!;

        Assert.Null(cleaned.LektoratTextsorte);
        Assert.Equal((ProfileCopies.HiddenPassage, ProfileCopies.HiddenPassage), (cleaned.Length!.Quote, cleaned.Length.Band.Quote));
        Assert.Equal((100, 200), (cleaned.Length.Band.Min, cleaned.Length.Band.Max));
    }
}
