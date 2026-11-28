using Geef.Atelier.Core.Domain.Checks;
using Geef.Atelier.Core.Domain.Review;
using Geef.Atelier.Infrastructure.Pipeline.Direct;

namespace Geef.Atelier.Tests.Review.Pipeline;

public sealed class ReviewedWriterPromptTests
{
    private static readonly RevisionPlan Plan = new("Der Aufbau trägt nicht.",
    [
        new PlanChange("Nenne den Termin zuerst.", "Wir freuen uns.", ["F1"], true, PlanChangeKinds.Change),
        new PlanChange("Der Ort fehlt.", "im Saal", ["F2"], true, PlanChangeKinds.Verify),
        new PlanChange("Check this passage against the request and the files: \"x\". If they say it, leave it word for word.", "x", ["F3"], true,
            PlanChangeKinds.Checkpoint),
        new PlanChange("The text has 90 words.", null, ["F4"], true, PlanChangeKinds.Fixed),
    ], ["Die Anrede"], [], PlanLengths.Shorter);

    private static string Prompt(RevisionPlan plan, bool documentMode) =>
        DirectWriterPrompts.Revision("Schreib eine Einladung.", OrderSourceBundle.Empty, plan, documentMode, "Alter Text.",
            "The text has 2 words.");

    [Fact]
    public void A_revision_lists_the_changes_the_points_to_check_and_the_fixed_points_with_the_rules()
    {
        var prompt = Prompt(Plan, documentMode: true).ReplaceLineEndings("\n");

        Assert.Contains("Your text is in draft.md. It was reviewed, and an editor decided what to change. The text has 2 words.\n", prompt);
        Assert.Contains("What is wrong overall: Der Aufbau trägt nicht.", prompt);
        Assert.Contains("Changes to make:\n1. [must] Nenne den Termin zuerst. Passage: \"Wir freuen uns.\"\n", prompt);
        Assert.Contains("Check first, then decide:\n- A reviewer says: Der Ort fehlt. Passage: \"im Saal\". Check this against the request and the text.", prompt);
        Assert.Contains("- Check this passage against the request and the files: \"x\".", prompt);
        Assert.Contains("Fix these as well (found by automatic checks):\n- The text has 90 words.\n", prompt);
        Assert.Contains("Do not touch:\n- Die Anrede\n", prompt);
        Assert.Contains("Length: The revised text should be shorter than it is now.", prompt);
        Assert.EndsWith(DirectWriterPrompts.RevisionRules + DirectWriterPrompts.RevisionOutputDocument, prompt);
        Assert.DoesNotContain("Alter Text.", prompt);
    }

    [Fact]
    public void Without_document_mode_the_text_travels_in_the_prompt()
    {
        var prompt = Prompt(Plan, documentMode: false);

        Assert.Contains("<<<TEXT\nAlter Text.\nTEXT>>>", prompt);
        Assert.EndsWith(DirectWriterPrompts.RevisionOutputApi, prompt);
    }

    [Fact]
    public void A_repair_names_only_what_got_worse()
    {
        var prompt = Prompt(new RevisionPlan(string.Empty,
            [new PlanChange("The text has 90 words.", null, ["F4"], true, PlanChangeKinds.Fixed)], [], [], PlanLengths.Same, Repair: true), true);

        Assert.Contains("Your revision is in draft.md. It fixed some things and broke others. Repair exactly these", prompt);
        Assert.Contains("- The text has 90 words.", prompt);
        Assert.DoesNotContain("Changes to make", prompt);
        Assert.DoesNotContain("What is wrong overall", prompt);
    }

    [Theory]
    [InlineData(100, null, "words", 115)]
    [InlineData(100, 110, "words", 110)]
    [InlineData(null, 200, "words", null)]
    public void The_writer_aims_above_a_minimum_and_never_above_the_maximum(int? min, int? max, string unit, int? target)
    {
        var guidance = WriterGuidance.From(RubricRules.Fallback(null),
            new LengthConstraint(LengthUnit.Words, min, max, "q", LengthKind.Range), copyEditFollows: true);

        Assert.Equal(target is { } t ? (t, unit) : null, guidance.Target);
    }

    [Fact]
    public void Without_guidance_the_first_pass_is_the_prompt_of_the_direct_path_and_with_it_the_block_stands_before_the_instruction()
    {
        var rubric = new ReviewRubric("Einladung", null, "Eltern", "Zusage", [new ReviewCriterion("C1", CriterionKind.Explicit, "Termin nennen", "q", "advisor")],
            false, null, ["Termin fehlt"], ["Termin zuerst"], RubricOrigin.Advisor);
        var plain = DirectWriterPrompts.FirstPass("b", OrderSourceBundle.Empty, true, null);
        var guided = DirectWriterPrompts.FirstPass("b", OrderSourceBundle.Empty, true, null,
            guidance: WriterGuidance.From(rubric, null, copyEditFollows: true)).ReplaceLineEndings("\n");

        Assert.Equal(plain, DirectWriterPrompts.FirstPass("b", OrderSourceBundle.Empty, true, null, guidance: null));
        Assert.Contains(DirectWriterPrompts.GuidanceLead + "\nReader: Eltern\nPurpose: Zusage\nIt will be checked against these points:\n- [asked for] Termin nennen\n", guided);
        Assert.Contains(DirectWriterPrompts.CopyEditSentence + "\n\nWrite the complete text into draft.md now.", guided);
        Assert.DoesNotContain(DirectWriterPrompts.CopyEditSentence, DirectWriterPrompts.FirstPass("b", OrderSourceBundle.Empty, true, null,
            guidance: WriterGuidance.From(rubric, null, copyEditFollows: false)));
    }
}
