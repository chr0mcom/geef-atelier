using Geef.Atelier.Core.Domain.Checks;
using Geef.Atelier.Core.Domain.FactCheck;
using Geef.Atelier.Core.Domain.Review;
using static Geef.Atelier.Tests.Review.Rules.ReviewRuleTestData;

namespace Geef.Atelier.Tests.Review.Rules;

public sealed class AcceptanceRuleTests
{
    private const string Base =
        "Sehr geehrte Frau Sommer,\n\nIhr Termin ist verschoben.\n\nDie Teilnahme kostet 40 Euro.\n\nWir melden uns bald bei Ihnen.";

    private const string Revised =
        "Sehr geehrte Frau Sommer,\n\nIhr Termin ist am 3. Mai um 10 Uhr.\n\nDie Teilnahme kostet 40 Euro.\n\nWir melden uns bald bei Ihnen.";

    private static readonly ReviewFinding Open = Finding("F1", FindingSource.Requirements, "Ihr Termin ist verschoben.",
        FindingDisposition.Blocking, FindingImpact.High, "C1");

    private static readonly Dictionary<string, FindingStatus> Fixed = new() { ["F1"] = FindingStatus.Resolved };

    private static ReviewFinding New(string excerpt, FindingSource source = FindingSource.Reader,
        FindingDisposition disposition = FindingDisposition.Hint, FindingImpact impact = FindingImpact.Medium, string? criterion = null,
        string? code = null) => Finding("F9", source, excerpt, disposition, impact, criterion, code);

    [Fact]
    public void A_confirmed_fix_without_new_harm_is_accepted()
    {
        var result = AcceptanceRule.Decide(Recheck(Base, Revised, [Open], Fixed));

        Assert.Equal(RoundDecision.Accepted, result.Decision);
        Assert.Equal(FindingStatus.Resolved, result.Status["F1"]);
        Assert.Contains("1 earlier point(s) were confirmed as fixed.", result.Reasons);
    }

    [Fact]
    public void A_new_finding_counts_against_the_new_version_only_in_a_changed_passage()
    {
        var changed = New("am 3. Mai um 10 Uhr");
        var untouched = New("Wir melden uns bald bei Ihnen.");
        var withoutQuote = Finding("F10", FindingSource.Requirements, null, FindingDisposition.Blocking, FindingImpact.High, "C3", missing: "Parkplatz");

        var result = AcceptanceRule.Decide(Recheck(Base, Revised, [Open], Fixed, [changed, untouched, withoutQuote]));

        Assert.Equal([changed], result.AgainstNew);
        Assert.Equal([untouched, withoutQuote], result.ForBoth);
        Assert.Equal(RoundDecision.Accepted, result.Decision);
    }

    [Fact]
    public void A_quote_that_also_stands_in_an_unchanged_passage_holds_for_both()
    {
        const string before = "Der Beitrag beträgt 40 Euro.\n\nAlter Absatz.";
        const string after = "Der Beitrag beträgt 40 Euro.\n\nNeu: Der Beitrag beträgt 40 Euro.";

        var result = AcceptanceRule.Decide(Recheck(before, after, found: [New("Der Beitrag beträgt 40 Euro.")]));

        Assert.Empty(result.AgainstNew);
        Assert.Single(result.ForBoth);
    }

    [Fact]
    public void A_paragraph_that_only_moved_is_not_a_changed_passage()
    {
        const string before = "Erster Absatz mit Inhalt.\n\nZweiter Absatz mit Inhalt.";
        const string after = "Zweiter Absatz mit Inhalt.\n\nErster Absatz mit Inhalt.";

        var result = AcceptanceRule.Decide(Recheck(before, after, found: [New("Erster Absatz mit Inhalt.")]));

        Assert.Empty(result.AgainstNew);
    }

    [Fact]
    public void A_contradiction_counts_against_the_new_version_when_either_passage_changed()
    {
        var contradiction = New("Wir melden uns bald bei Ihnen.", code: ReviewFindingCodes.Contradiction,
            impact: FindingImpact.High) with { Excerpt2 = "am 3. Mai um 10 Uhr" };

        var result = AcceptanceRule.Decide(Recheck(Base, Revised, [Open], Fixed, [contradiction]));

        Assert.Single(result.AgainstNew);
        Assert.Equal(RoundDecision.Rejected, result.Decision);
        Assert.Contains("The changed passages have 1 new serious problem(s).", result.Reasons);
    }

    [Theory]
    [InlineData(false, RoundDecision.Repair)]
    [InlineData(true, RoundDecision.Rejected)]
    public void A_new_blocking_finding_in_a_changed_passage_is_hard_worse(bool repairUsed, RoundDecision expected)
    {
        var blocking = New("am 3. Mai um 10 Uhr", FindingSource.Requirements, FindingDisposition.Blocking, FindingImpact.High, "C4");

        var result = AcceptanceRule.Decide(Recheck(Base, Revised, [Open], Fixed, [blocking], repairUsed: repairUsed));

        Assert.Equal(expected, result.Decision);
    }

    [Theory]
    [InlineData(FactFindingMetadata.UnsupportedCode)]
    [InlineData(FactFindingMetadata.InstructionCode)]
    [InlineData(FactFindingMetadata.SupersededCode)]
    public void A_new_fact_finding_in_a_changed_passage_is_hard_worse_also_as_a_hint(string code)
    {
        var fact = New("am 3. Mai um 10 Uhr", FindingSource.Facts, code: code) with { CheckPoint = true };

        Assert.Equal(RoundDecision.Repair, AcceptanceRule.Decide(Recheck(Base, Revised, [Open], Fixed, [fact])).Decision);
    }

    [Fact]
    public void A_check_that_falls_from_passed_to_failed_is_hard_worse_even_when_it_does_not_block()
    {
        var length = new DerivedLength(new LengthConstraint(LengthUnit.Words, 10, 25, "kurz"), "as stated, with 5 % tolerance", "kurz");
        var longer = Revised + " " + Words(30);
        var input = Recheck(Base, longer, [Open], Fixed,
            beforeChecks: FindingAcceptance.Checks(Base, OrderConstraints.None, false, length),
            afterChecks: FindingAcceptance.Checks(longer, OrderConstraints.None, false, length));

        var result = AcceptanceRule.Decide(input);

        Assert.Equal(RoundDecision.Repair, result.Decision);
        Assert.Equal([DraftCheckCodes.DerivedLength], result.RegressedChecks);
        Assert.Equal(FindingSource.Checks, Assert.Single(result.AgainstNew).Source);
        Assert.False(RevisionPlanRules.ForRepair(result, false).IsEmpty);
    }

    [Fact]
    public void A_new_wrong_calculation_counts_although_the_earlier_version_had_no_calculation()
    {
        const string wrong = "Zusammen sind das 22 + 31 + 19 = 90 Euro.";
        var after = Revised + "\n\n" + wrong;

        var result = AcceptanceRule.Decide(Recheck(Base, after, [Open], Fixed));

        Assert.Equal([DraftCheckCodes.Arithmetic], result.RegressedChecks);
    }

    private static (ReviewFinding Finding, OrderConstraints Constraints) OpenLength(string text)
    {
        var constraints = MaxWords(100, "höchstens 100 Wörter");
        return (FindingAcceptance.FromChecks(FindingAcceptance.Checks(text, constraints, false, null), 1).Single() with { Id = "F1" }, constraints);
    }

    [Fact]
    public void A_check_that_now_passes_resolves_its_finding_and_one_that_still_fails_stays()
    {
        var (finding, constraints) = OpenLength(Words(200));

        var fixedNow = AcceptanceRule.Decide(Recheck(Words(200), Words(90), [finding], constraints: constraints));
        var stillLong = AcceptanceRule.Decide(Recheck(Words(200), Words(190), [finding], constraints: constraints,
            found: FindingAcceptance.FromChecks(FindingAcceptance.Checks(Words(190), constraints, false, null), 2)));

        Assert.Equal((RoundDecision.Accepted, FindingStatus.Resolved), (fixedNow.Decision, fixedNow.Status["F1"]));
        Assert.Equal((RoundDecision.Rejected, FindingStatus.StillThere), (stillLong.Decision, stillLong.Status["F1"]));
        Assert.Empty(stillLong.AgainstNew);
        Assert.Empty(stillLong.ForBoth);
    }

    [Fact]
    public void A_length_that_no_longer_blocks_but_still_misses_counts_as_fixed_with_a_remaining_hint_for_both()
    {
        var (finding, constraints) = OpenLength(Words(200));

        var result = AcceptanceRule.Decide(Recheck(Words(200), Words(110), [finding], constraints: constraints));

        Assert.Equal(RoundDecision.Accepted, result.Decision);
        Assert.Equal(FindingDisposition.Hint, Assert.Single(result.ForBoth).Disposition);
        Assert.Empty(result.RegressedChecks);
    }

    [Fact]
    public void A_length_that_starts_to_block_is_hard_worse()
    {
        var (finding, constraints) = OpenLength(Words(110));

        var result = AcceptanceRule.Decide(Recheck(Words(110), Words(200), [finding], constraints: constraints));

        Assert.Equal(RoundDecision.Repair, result.Decision);
        Assert.Equal(FindingDisposition.Blocking, Assert.Single(result.AgainstNew).Disposition);
    }

    [Fact]
    public void A_fact_finding_is_resolved_only_when_the_check_answered_and_the_passage_is_gone()
    {
        var fact = Finding("F1", FindingSource.Facts, "Die Teilnahme kostet 40 Euro.", FindingDisposition.Blocking);
        var removed = Base.Replace("Die Teilnahme kostet 40 Euro.", "Die Teilnahme ist frei.");
        var reworded = Base.Replace("40 Euro", "45 Euro");
        var withoutFacts = AllAnswered.Where(s => s != FindingSource.Facts).ToHashSet();

        Assert.Equal(FindingStatus.Resolved, AcceptanceRule.Decide(Recheck(Base, removed, [fact])).Status["F1"]);
        Assert.Equal(FindingStatus.Resolved, AcceptanceRule.Decide(Recheck(Base, reworded, [fact])).Status["F1"]);
        Assert.Equal(FindingStatus.StillThere, AcceptanceRule.Decide(Recheck(Base, Revised, [fact])).Status["F1"]);
        Assert.Equal(FindingStatus.Unknown, AcceptanceRule.Decide(Recheck(Base, removed, [fact], answered: withoutFacts)).Status["F1"]);
    }

    [Fact]
    public void A_fact_passage_with_other_quotation_marks_still_stands()
    {
        var fact = Finding("F1", FindingSource.Facts, "das „beste“ Angebot der Stadt");
        var before = "Wir sind das „beste“ Angebot der Stadt.";
        var after = "Wir sind das \"beste\" Angebot der Stadt. Neu.";

        Assert.Equal(FindingStatus.StillThere, AcceptanceRule.Decide(Recheck(before, after, [fact])).Status["F1"]);
    }

    [Theory]
    [InlineData("met", FindingStatus.Resolved)]
    [InlineData("violated", FindingStatus.StillThere)]
    [InlineData("unclear", FindingStatus.Unknown)]
    [InlineData("not_judged", FindingStatus.Unknown)]
    public void Without_a_statement_the_verdict_about_the_criterion_stands_in(string verdict, FindingStatus expected)
    {
        var result = AcceptanceRule.Decide(Recheck(Base, Revised, [Open], verdicts: [new CriterionVerdict("C1", verdict, null)]));

        Assert.Equal(expected, result.Status["F1"]);
    }

    [Fact]
    public void A_fixed_claim_that_contradicts_the_verdict_about_an_unchanged_passage_does_not_count()
    {
        var sameCriterion = Finding("F9", FindingSource.Requirements, null, FindingDisposition.Blocking, FindingImpact.High, "C1", missing: "Termin");

        var result = AcceptanceRule.Decide(Recheck(Base, Revised, [Open], Fixed, [sameCriterion],
            verdicts: [new CriterionVerdict("C1", "violated", null)]));

        Assert.Equal(FindingStatus.StillThere, result.Status["F1"]);
        Assert.Empty(result.ForBoth);
        Assert.Empty(result.AgainstNew);
        Assert.Equal(RoundDecision.Rejected, result.Decision);
    }

    [Theory]
    [InlineData(FindingStatus.StillThere)]
    [InlineData(FindingStatus.Resolved)]
    [InlineData(null)]
    public void A_criterion_still_violated_is_the_earlier_finding_and_no_new_blocker(FindingStatus? reported)
    {
        var again = New("am 3. Mai um 10 Uhr", FindingSource.Requirements, FindingDisposition.Blocking, FindingImpact.High, "C1");
        var states = reported is { } state
            ? new Dictionary<string, FindingStatus> { ["F1"] = state }
            : new Dictionary<string, FindingStatus>();

        var result = AcceptanceRule.Decide(Recheck(Base, Revised, [Open], states, [again],
            verdicts: [new CriterionVerdict("C1", "violated", null)]));

        Assert.Equal(Open.Fingerprint, again.Fingerprint);
        Assert.Equal(FindingStatus.StillThere, result.Status["F1"]);
        Assert.Empty(result.AgainstNew);
        Assert.Empty(result.ForBoth);
        Assert.Equal(RoundDecision.Rejected, result.Decision);
    }

    [Fact]
    public void A_finding_reported_again_while_still_open_is_not_new()
    {
        var fact = Finding("F1", FindingSource.Facts, "Die Teilnahme kostet 40 Euro.");
        var again = Finding("F7", FindingSource.Facts, "Teilnahme kostet 40 Euro");

        var result = AcceptanceRule.Decide(Recheck(Base, Revised, [fact], found: [again]));

        Assert.Empty(result.ForBoth);
        Assert.Empty(result.AgainstNew);
    }

    [Fact]
    public void A_hint_that_turns_out_to_block_is_new()
    {
        var unclear = Finding("F1", FindingSource.Requirements, null, FindingDisposition.Hint, criterion: "C1", code: ReviewFindingCodes.Unclear);
        var violated = New("Wir melden uns bald bei Ihnen.", FindingSource.Requirements, FindingDisposition.Blocking, FindingImpact.High, "C1");

        var result = AcceptanceRule.Decide(Recheck(Base, Revised, [unclear], found: [violated]));

        Assert.Single(result.ForBoth);
    }

    [Fact]
    public void Nothing_fixed_and_nothing_unknown_is_rejected()
    {
        var result = AcceptanceRule.Decide(Recheck(Base, Revised, [Open],
            new Dictionary<string, FindingStatus> { ["F1"] = FindingStatus.StillThere }));

        Assert.Equal(RoundDecision.Rejected, result.Decision);
    }

    [Fact]
    public void Failed_reviewers_never_count_as_fixed_and_leave_the_version_unconfirmed()
    {
        var withoutRequirements = AllAnswered.Where(s => s != FindingSource.Requirements).ToHashSet();

        var result = AcceptanceRule.Decide(Recheck(Base, Revised, [Open], Fixed, answered: withoutRequirements));

        Assert.Equal(FindingStatus.Unknown, result.Status["F1"]);
        Assert.Equal(RoundDecision.Unconfirmed, result.Decision);
    }

    [Fact]
    public void Enough_confirmed_fixes_are_accepted_although_another_reviewer_failed()
    {
        var reader = Finding("F2", FindingSource.Reader, "Wir melden uns bald bei Ihnen.");
        var withoutReader = AllAnswered.Where(s => s != FindingSource.Reader).ToHashSet();

        var result = AcceptanceRule.Decide(Recheck(Base, Revised, [Open, reader], Fixed, answered: withoutReader));

        Assert.Equal(RoundDecision.Accepted, result.Decision);
        Assert.Equal(FindingStatus.Unknown, result.Status["F2"]);
    }

    [Fact]
    public void Unverified_findings_never_count()
    {
        var unverified = New("am 3. Mai um 10 Uhr", FindingSource.Requirements, FindingDisposition.Unverified, FindingImpact.High, "C5");

        var result = AcceptanceRule.Decide(Recheck(Base, Revised, [Open], Fixed, [unverified]));

        Assert.Equal(RoundDecision.Accepted, result.Decision);
        Assert.Empty(result.AgainstNew);
        Assert.Empty(result.ForBoth);
    }

    [Theory]
    [InlineData(Base)]
    [InlineData("Sehr geehrte Frau Sommer,\r\n\r\nIhr Termin ist verschoben.\r\n\r\nDie Teilnahme kostet 40 Euro.\r\n\r\nWir melden uns bald bei Ihnen.\r\n")]
    public void A_text_word_for_word_as_before_is_unchanged(string after)
    {
        var result = AcceptanceRule.Decide(Recheck(Base, after, [Open], Fixed));

        Assert.Equal(RoundDecision.Unchanged, result.Decision);
        Assert.Equal(FindingStatus.StillThere, result.Status["F1"]);
    }

    [Fact]
    public void A_repair_that_changes_nothing_is_unchanged_against_the_version_to_repair()
    {
        var result = AcceptanceRule.Decide(Recheck(Base, Revised, [Open], Fixed, writingBase: Revised, repairUsed: true));

        Assert.Equal(RoundDecision.Unchanged, result.Decision);
        Assert.Equal(FindingStatus.Unknown, result.Status["F1"]);
    }

    [Fact]
    public void A_long_text_with_many_findings_is_decided_quickly()
    {
        var before = string.Join("\n\n", Enumerable.Range(0, 2_000).Select(i => $"Absatz {i} beschreibt den Ablauf im Lager genau."));
        var after = before.Replace("Absatz 7 beschreibt", "Absatz 7 erklärt");
        var earlier = Enumerable.Range(0, 30).Select(i => Finding($"F{i}", FindingSource.Facts, $"Absatz {i * 50} beschreibt den Ablauf")).ToList();
        var found = Enumerable.Range(0, 30).Select(i => New($"Absatz {i * 60 + 1} beschreibt den Ablauf")).ToList();
        var watch = System.Diagnostics.Stopwatch.StartNew();

        AcceptanceRule.Decide(Recheck(before, after, earlier, found: found));

        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(20), watch.Elapsed.ToString());
    }
}
