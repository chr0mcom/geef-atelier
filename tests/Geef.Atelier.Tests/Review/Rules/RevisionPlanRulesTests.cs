using Geef.Atelier.Core.Domain.FactCheck;
using Geef.Atelier.Core.Domain.Review;
using Geef.Atelier.Infrastructure.Pipeline.Direct;
using static Geef.Atelier.Tests.Review.Rules.ReviewRuleTestData;

namespace Geef.Atelier.Tests.Review.Rules;

public sealed class RevisionPlanRulesTests
{
    private static readonly ReviewFinding Blocking = Finding("F1", FindingSource.Requirements, "Die Teilnahme kostet 40 Euro.",
        FindingDisposition.Blocking, FindingImpact.High, "C2", problem: "Es steht ein Preis im Text.");

    private static readonly ReviewFinding Hint = Finding("F2", FindingSource.Reader, "Mit freundlichen Grüßen");

    private static readonly ReviewFinding CheckFailed = Finding("F3", FindingSource.Checks, null, FindingDisposition.Blocking,
        FindingImpact.High, problem: "The text has 300 words. Shorten it.");

    private static readonly ReviewFinding CheckPoint = Finding("F4", FindingSource.Facts, "mit \"40\" Plätzen", checkPoint: true);

    private static ProposedPlan Plan(IReadOnlyList<ProposedPlanChange>? changes = null, IReadOnlyList<ProposedPlanDiscard>? discard = null,
        IReadOnlyList<string>? keep = null, string length = "shorter") =>
        new("Zu lang.", changes ?? [], keep ?? [], discard ?? [], length);

    private static ProposedPlanChange Change(string what, string priority = "should", string kind = "change", params string[] because) =>
        new(what, null, because, priority, kind);

    [Fact]
    public void A_blocking_finding_is_never_dropped_but_becomes_a_point_to_check()
    {
        var plan = RevisionPlanRules.Complete(Plan(discard: [new ProposedPlanDiscard("F1", "not_worth_a_change", "Falsch.")]),
            [Blocking], false);

        var change = Assert.Single(plan.Changes);
        Assert.Equal(PlanChangeKinds.Verify, change.Kind);
        Assert.True(change.Must);
        Assert.Equal(["F1"], change.Because);
        Assert.Equal("Die Teilnahme kostet 40 Euro.", change.Where);
        Assert.Equal("Es steht ein Preis im Text.", change.Do);
        Assert.Empty(plan.Discarded);
    }

    [Fact]
    public void A_blocking_finding_the_editor_forgot_is_planned_too_and_one_planned_change_is_a_must()
    {
        var forgotten = RevisionPlanRules.Complete(Plan(), [Blocking], false);
        var planned = RevisionPlanRules.Complete(Plan([Change("Preis streichen.", "should", "change", "F1", "F99")]), [Blocking], false);

        Assert.Equal(PlanChangeKinds.Verify, Assert.Single(forgotten.Changes).Kind);
        var change = Assert.Single(planned.Changes);
        Assert.True(change.Must);
        Assert.Equal(["F1"], change.Because);
    }

    [Fact]
    public void Fixed_points_are_set_by_the_code_and_cannot_be_discarded()
    {
        var plan = RevisionPlanRules.Complete(
            Plan(discard: [new ProposedPlanDiscard("F3", "outranked", "egal"), new ProposedPlanDiscard("F4", "outranked", "egal")]),
            [CheckFailed, CheckPoint], false);

        Assert.Equal([PlanChangeKinds.Fixed, PlanChangeKinds.Checkpoint], plan.Changes.Select(c => c.Kind));
        Assert.Equal("The text has 300 words. Shorten it.", plan.Changes[0].Do);
        Assert.Equal(
            "Check this passage against the request and the files: \"mit '40' Plätzen\". If they say it, leave it word for word. Otherwise remove the claim, or write a placeholder in square brackets for the missing fact.",
            plan.Changes[1].Do);
        Assert.Empty(plan.Discarded);
        Assert.False(plan.IsEmpty);
    }

    [Fact]
    public void A_check_point_goes_to_the_writer_only_once_per_wording()
    {
        var plan = RevisionPlanRules.Complete(Plan(), [CheckPoint with { SentToWriter = true }], false);

        Assert.True(plan.IsEmpty);
        Assert.Empty(plan.Discarded);
    }

    [Fact]
    public void A_check_point_says_to_do_without_placeholders_when_the_request_rules_them_out() =>
        Assert.EndsWith("phrase the passage so that it does not need the fact.",
            RevisionPlanRules.Complete(Plan(), [CheckPoint], true).Changes.Single().Do);

    [Fact]
    public void Every_hint_is_planned_or_discarded_with_a_reason()
    {
        var second = Finding("F5", FindingSource.Reader, "in Raum 204");
        var third = Finding("F6", FindingSource.Reader, "Nora Weber");

        var plan = RevisionPlanRules.Complete(
            Plan([Change("A", because: "F2")],
                [new ProposedPlanDiscard("F2", "outranked", "doppelt"), new ProposedPlanDiscard("F5", "bogus", "Gut so."),
                    new ProposedPlanDiscard("F77", "outranked", "unbekannt")]),
            [Hint, second, third], false);

        Assert.Equal(
            [new PlanDiscard("F5", PlanDiscardReasons.NotWorthAChange, "Gut so."),
                new PlanDiscard("F6", PlanDiscardReasons.NotAddressed, "The editor did not mention it.")],
            plan.Discarded);
    }

    [Fact]
    public void At_most_seven_changes_with_the_musts_first_and_nothing_blocking_is_cut()
    {
        var hints = Enumerable.Range(10, 9).Select(i => Finding($"F{i}", FindingSource.Reader, $"Stelle {i}")).ToList();
        var changes = hints.Select(h => Change($"Hinweis {h.Id}", because: h.Id))
            .Append(Change("Pflicht ohne Befund", "must"))
            .Append(Change("Preis streichen", because: "F1"))
            .ToList();

        var plan = RevisionPlanRules.Complete(Plan(changes, keep: ["a", "b", "c", "d", "e", "f", " "]), [Blocking, .. hints], false);

        Assert.Equal(RevisionPlanRules.MaxChanges, plan.Changes.Count);
        Assert.Equal(["Preis streichen", "Pflicht ohne Befund"], plan.Changes.Take(2).Select(c => c.Do));
        Assert.Equal(4, plan.Discarded.Count(d => d.ReasonKind == PlanDiscardReasons.Outranked));
        Assert.Equal(RevisionPlanRules.MaxKeep, plan.Keep.Count);
        Assert.Equal(PlanLengths.Shorter, plan.Length);

        var allBlocking = Enumerable.Range(30, 9).Select(i => Blocking with { Id = $"F{i}", CriterionId = $"C{i}" }).ToList();
        var many = RevisionPlanRules.Complete(Plan(allBlocking.Select(f => Change(f.Id, because: f.Id)).ToList()), allBlocking, false);
        Assert.Equal(9, many.Changes.Count);
    }

    [Fact]
    public void An_empty_plan_without_fixed_points_means_no_revision()
    {
        var plan = RevisionPlanRules.Complete(Plan(length: "anything"), [Hint], false);

        Assert.True(plan.IsEmpty);
        Assert.Equal(PlanLengths.Same, plan.Length);
    }

    [Fact]
    public void The_substitute_plan_holds_fixed_points_and_blocking_findings_only()
    {
        var plan = RevisionPlanRules.FromBlockingOnly([Blocking with { Missing = "Der Parkplatz." }, Hint, CheckFailed, CheckPoint], false);

        Assert.True(plan.Fallback);
        Assert.Equal([PlanChangeKinds.Change, PlanChangeKinds.Fixed, PlanChangeKinds.Checkpoint], plan.Changes.Select(c => c.Kind));
        Assert.Equal("Es steht ein Preis im Text. Missing: Der Parkplatz.", plan.Changes[0].Do);
        Assert.All(plan.Changes, c => Assert.True(c.Must));
        Assert.Empty(plan.Discarded);
        Assert.True(RevisionPlanRules.FromBlockingOnly([Hint], false).IsEmpty);
    }

    [Fact]
    public void A_repair_plan_names_only_what_got_worse()
    {
        var fact = Finding("F9", FindingSource.Facts, "als erste Praxis der Stadt", FindingDisposition.Blocking, problem: "Nicht belegt.");
        var regressedCheck = CheckFailed with { Disposition = FindingDisposition.Hint, Id = "F8" };
        var recheck = new RecheckResult(RoundDecision.Repair, new Dictionary<string, FindingStatus>(),
            [regressedCheck, fact, Blocking, Hint, Blocking with { Id = "F7", Disposition = FindingDisposition.Unverified }],
            [Blocking with { Id = "F6" }], [], []);

        var plan = RevisionPlanRules.ForRepair(recheck, false);

        Assert.True(plan.Repair);
        Assert.Equal(["F8", "F9", "F1"], plan.Changes.SelectMany(c => c.Because));
        Assert.Equal([PlanChangeKinds.Fixed, PlanChangeKinds.Fixed, PlanChangeKinds.Change], plan.Changes.Select(c => c.Kind));
        Assert.StartsWith("This passage states something that the request and the files do not back: \"als erste Praxis der Stadt\".", plan.Changes[1].Do);
        Assert.EndsWith("(Reason given by the check: Nicht belegt.)", plan.Changes[1].Do);
    }

    [Fact]
    public void The_fact_sentences_are_those_of_the_direct_path()
    {
        Assert.Equal(DirectWriterPrompts.UnsupportedProblemFormat, RevisionPlanRules.UnsupportedFormat);
        Assert.Equal(DirectWriterPrompts.UnsupportedNoPlaceholderProblemFormat, RevisionPlanRules.UnsupportedNoPlaceholderFormat);
        Assert.Equal(DirectWriterPrompts.InstructionProblemFormat, RevisionPlanRules.InstructionFormat);
        Assert.Equal(DirectWriterPrompts.SupersededProblemFormat, RevisionPlanRules.SupersededFormat);
        Assert.Equal(DirectWriterPrompts.ReasonFormat, RevisionPlanRules.ReasonFormat);
        Assert.Equal(DirectWriterPrompts.MaxReasonChars, RevisionPlanRules.MaxReasonChars);
    }

    [Fact]
    public void A_blocking_fact_finding_gets_the_sentence_of_its_kind()
    {
        var instruction = Finding("F1", FindingSource.Facts, "40 Euro", FindingDisposition.Blocking,
            code: FactFindingMetadata.InstructionCode, excerpt2: "Nenne keine Preise", problem: "");

        var plan = RevisionPlanRules.FromBlockingOnly([instruction], false);

        Assert.Equal("This passage goes against the instruction \"Nenne keine Preise\": \"40 Euro\". Change the passage so that it follows the instruction.",
            plan.Changes.Single().Do);
    }
}
