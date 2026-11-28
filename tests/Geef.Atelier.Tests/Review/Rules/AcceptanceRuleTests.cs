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
        Assert.Contains("1 earlier point was fixed, or the passage it was about is gone.", result.Reasons);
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
        var note = Finding("F1", FindingSource.Reader, "Ihr Termin ist verschoben.");
        var contradiction = New("Wir melden uns bald bei Ihnen.", code: ReviewFindingCodes.Contradiction,
            impact: FindingImpact.High) with { Excerpt2 = "am 3. Mai um 10 Uhr" };

        var result = AcceptanceRule.Decide(Recheck(Base, Revised, [note], Fixed, [contradiction]));

        Assert.Single(result.AgainstNew);
        Assert.Equal(RoundDecision.Rejected, result.Decision);
        Assert.Contains("The rewritten passages have 1 new serious problem.", result.Reasons);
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
    public void A_new_fact_point_weighs_less_than_a_fixed_requirement_and_counts_when_nothing_is_fixed(string code)
    {
        var fact = New("am 3. Mai um 10 Uhr", FindingSource.Facts, code: code) with { CheckPoint = true };

        var fixedRequirement = AcceptanceRule.Decide(Recheck(Base, Revised, [Open], Fixed, [fact]));
        var nothingFixed = AcceptanceRule.Decide(Recheck(Base, Revised, [Open], found: [fact]));

        Assert.Equal(RoundDecision.Accepted, fixedRequirement.Decision);
        Assert.Equal([fact], fixedRequirement.AgainstNew);
        Assert.Equal(RoundDecision.Rejected, nothingFixed.Decision);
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
    [InlineData("unclear", FindingStatus.StillThere)]
    [InlineData("not_judged", FindingStatus.StillThere)]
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
    public void A_finder_that_answered_without_a_word_about_its_finding_leaves_it_open_and_not_unchecked()
    {
        var note = Finding("F1", FindingSource.Reader, "Wir melden uns bald bei Ihnen.");

        var result = AcceptanceRule.Decide(Recheck(Base, Revised, [note]));

        Assert.Equal(FindingStatus.StillThere, result.Status["F1"]);
        Assert.Equal(RoundDecision.Rejected, result.Decision);
        Assert.DoesNotContain(result.Reasons, r => r.Contains("could not be checked again", StringComparison.Ordinal));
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

    private static string Score(int best, int revised) =>
        $"Score of open problems (lower is better): {best} for the best draft so far, {revised} for the new one. A point you asked for that is not met, or a failed automatic check, counts 3; another problem that has to be fixed counts 2; a passage the fact check flagged counts 1.";

    private static ReviewFinding Fact(string id, string excerpt, FindingImpact impact = FindingImpact.High) =>
        Finding(id, FindingSource.Facts, excerpt, impact: impact, checkPoint: true);

    private static (string Before, string After, List<ReviewFinding> Earlier) ManyClaims(int claims, int fixedClaims)
    {
        var sentences = Enumerable.Range(1, claims).Select(i => $"Behauptung Nummer {i} steht ohne Beleg im Text.").ToList();
        var before = string.Join("\n\n", sentences);
        var after = string.Join("\n\n", sentences.Select((s, i) => i < fixedClaims ? $"Absatz {i + 1} ist jetzt belegt formuliert." : s));
        var earlier = sentences.Select((s, i) => Fact($"F{i + 1}", s)).ToList();
        return (before, after, earlier);
    }

    [Fact]
    public void One_new_fact_point_does_not_stop_a_revision_that_fixes_many()
    {
        var (before, after, earlier) = ManyClaims(8, 7);
        var added = "Neu: Das Vereinsheim wird jedes Jahr gestrichen.";

        var result = AcceptanceRule.Decide(Recheck(before, after + "\n\n" + added, earlier, found: [Fact("F20", added)]));

        Assert.Equal(RoundDecision.Accepted, result.Decision);
        Assert.Single(result.AgainstNew);
        Assert.Contains(Score(8, 2), result.Reasons);
    }

    [Theory]
    [InlineData(false, RoundDecision.Repair)]
    [InlineData(true, RoundDecision.Rejected)]
    public void Many_new_fabrications_are_not_accepted_for_one_fixed_requirement(bool repairUsed, RoundDecision expected)
    {
        var requirement = Finding("F9", FindingSource.Requirements, "Ihr Termin ist verschoben.",
            FindingDisposition.Blocking, FindingImpact.High, "C1");
        string[] invented =
        [
            "Der Rasen wird täglich gemessen.", "Alle Mitglieder helfen mit.", "Die Stadt hat uns ausgezeichnet.",
            "Der Verein ist der älteste im Land.", "Jede Woche kommen hundert Gäste.",
        ];
        var found = invented.Select((s, i) => Fact($"F{20 + i}", s)).ToArray();

        var result = AcceptanceRule.Decide(Recheck(Base, Revised + "\n\n" + string.Join("\n\n", invented), [requirement],
            new Dictionary<string, FindingStatus> { ["F9"] = FindingStatus.Resolved }, found, repairUsed: repairUsed));

        Assert.Equal(expected, result.Decision);
        Assert.Equal(found.Select(f => f.Id), result.Regressions!.Select(f => f.Id));
        Assert.Equal(5, RevisionPlanRules.ForRepair(result, false).Changes.Count);
        Assert.Contains(Score(3, 5), result.Reasons);
    }

    [Theory]
    [InlineData(1, RoundDecision.Accepted)]
    [InlineData(2, RoundDecision.Accepted)]
    [InlineData(3, RoundDecision.Rejected)]
    [InlineData(4, RoundDecision.Repair)]
    public void A_fixed_requirement_weighs_as_much_as_three_fact_points(int invented, RoundDecision expected)
    {
        var sentences = Enumerable.Range(1, invented).Select(i => $"Neue Angabe Nummer {i} kennt das Material nicht.").ToList();
        var found = sentences.Select((s, i) => Fact($"F{20 + i}", s, FindingImpact.Medium)).ToList();

        var result = AcceptanceRule.Decide(Recheck(Base, Revised + "\n\n" + string.Join("\n\n", sentences), [Open], Fixed, found));

        Assert.Equal(expected, result.Decision);
    }

    /// <summary>The mirror case of the rule: a first version with clean facts that misses one thing the person asked for.</summary>
    [Fact]
    public void A_version_that_adds_the_one_missing_requirement_and_one_fact_point_is_accepted()
    {
        var missing = Finding("F1", FindingSource.Requirements, null, FindingDisposition.Blocking, FindingImpact.High, "C1", missing: "Datum");
        var added = Fact("F20", "Die Teilnahme ist für alle ein Gewinn.");

        var result = AcceptanceRule.Decide(Recheck(Base, Revised + "\n\nDie Teilnahme ist für alle ein Gewinn.", [missing], Fixed,
            [added], verdicts: [new CriterionVerdict("C1", "met", null)]) with
        {
            BaseVerdicts = [new CriterionVerdict("C1", "violated", null)],
            AskedCriteria = new HashSet<string> { "C1" },
        });

        Assert.Equal(RoundDecision.Accepted, result.Decision);
        Assert.Equal([added], result.AgainstNew);
        Assert.Contains(Score(3, 1), result.Reasons);
    }

    [Theory]
    [InlineData(FindingSource.Facts)]
    [InlineData(FindingSource.Requirements)]
    public void A_version_a_check_of_the_best_one_did_not_read_never_replaces_it(FindingSource missing)
    {
        var length = new DerivedLength(new LengthConstraint(LengthUnit.Words, 1, 25, "kurz"), "as stated, with 5 % tolerance", "kurz");
        var tooLong = Base + " " + Words(40);
        var input = Recheck(tooLong, Revised, [Open], Fixed, answered: AllAnswered.Where(s => s != missing).ToHashSet(),
            beforeChecks: FindingAcceptance.Checks(tooLong, OrderConstraints.None, false, length),
            afterChecks: FindingAcceptance.Checks(Revised, OrderConstraints.None, false, length));

        var result = AcceptanceRule.Decide(input);

        Assert.Equal(RoundDecision.Unconfirmed, result.Decision);
        Assert.Contains(result.Reasons, r => r.Contains("could not be compared fairly", StringComparison.Ordinal));
    }

    [Fact]
    public void A_violation_that_cites_nothing_findable_still_breaks_a_criterion_the_best_version_met()
    {
        var unproven = Finding("F9", FindingSource.Requirements, null, FindingDisposition.Unverified, FindingImpact.Medium, "C4",
            problem: "Der Ort fehlt jetzt.") with { Id = ReviewFinding.UnassignedId };

        var result = AcceptanceRule.Decide(Recheck(Base, Revised, [Open], Fixed, [unproven],
            verdicts: [new CriterionVerdict("C4", "not_judged", null, UnprovenViolation: true)]) with
        {
            BaseVerdicts = [new CriterionVerdict("C4", "met", null)],
            AskedCriteria = new HashSet<string> { "C1", "C4" },
        });

        Assert.Equal(RoundDecision.Repair, result.Decision);
        var broken = Assert.Single(result.Regressions!);
        Assert.Equal((FindingDisposition.Hint, "C4"), (broken.Disposition, broken.CriterionId));
        Assert.Equal("Der Ort fehlt jetzt.", Assert.Single(RevisionPlanRules.ForRepair(result, false).Changes).Do);
        Assert.Contains("The new draft no longer meets 1 point you asked for that the best draft so far met.", result.Reasons);
    }

    [Fact]
    public void An_unproven_violation_keeps_an_earlier_finding_open_whatever_the_reviewer_says_about_it()
    {
        var result = AcceptanceRule.Decide(Recheck(Base, Revised, [Open], Fixed,
            verdicts: [new CriterionVerdict("C1", "not_judged", null, UnprovenViolation: true)]));

        Assert.Equal(FindingStatus.StillThere, result.Status["F1"]);
    }

    [Theory]
    [InlineData("Bitte nennen Sie die Nummer 0170 123456.", "Die Rufnummer fehlt.", true)]
    [InlineData("Nennen Sie die Telefonnummer.", "Die Telefonnummer fehlt.", false)]
    public void Something_missing_that_the_best_version_demonstrably_held_counts_against_the_new_one(string request, string missing,
        bool againstNew)
    {
        const string before = "Ihr Termin ist verschoben.\n\nSie erreichen uns unter 0170 / 123456.";
        const string after = "Ihr Termin ist am 3. Mai.\n\nWir freuen uns auf Sie.";
        var gone = Finding("F9", FindingSource.Requirements, null, FindingDisposition.Blocking, FindingImpact.High, "C5", missing: missing);

        var result = AcceptanceRule.Decide(Recheck(before, after, [Open], Fixed, [gone]) with
        {
            AskedCriteria = new HashSet<string> { "C1", "C5" },
            CriterionQuotes = new Dictionary<string, string> { ["C5"] = request },
        });

        Assert.Equal(againstNew ? [gone] : [], result.AgainstNew);
        Assert.Equal(againstNew ? [] : [gone], result.ForBoth);
        Assert.Equal(againstNew ? RoundDecision.Repair : RoundDecision.Accepted, result.Decision);
    }

    [Fact]
    public void A_new_fact_point_in_a_passage_both_versions_hold_counts_for_both()
    {
        var (before, after, earlier) = ManyClaims(2, 1);
        var both = before + "\n\nDer Verein besteht seit vielen Jahren.";
        var revised = after + "\n\nDer Verein besteht seit vielen Jahren.";

        var result = AcceptanceRule.Decide(Recheck(both, revised, earlier,
            found: [Fact("F20", "Der Verein besteht seit vielen Jahren.")]));

        Assert.Equal(RoundDecision.Accepted, result.Decision);
        Assert.Single(result.ForBoth);
        Assert.Contains(Score(3, 2), result.Reasons);
    }

    [Fact]
    public void Facts_are_not_compared_when_the_fact_check_did_not_read_the_best_version()
    {
        var note = Finding("F1", FindingSource.Reader, "Ihr Termin ist verschoben.");
        var found = New("am 3. Mai um 10 Uhr", FindingSource.Facts, code: FactFindingMetadata.UnsupportedCode);
        var input = Recheck(Base, Revised, [note], Fixed, [found]) with
        {
            BaseAnswered = AllAnswered.Where(s => s != FindingSource.Facts).ToHashSet(),
        };

        Assert.Equal(RoundDecision.Accepted, AcceptanceRule.Decide(input).Decision);
    }

    private static RecheckInput Criterion(string? verdictOnBase, ReviewFinding found, bool repairUsed = false) =>
        Recheck(Base, Revised, [Open], Fixed, [found], repairUsed: repairUsed,
            verdicts: [new CriterionVerdict("C4", "violated", null)]) with
        {
            BaseVerdicts = verdictOnBase is null ? [] : [new CriterionVerdict("C4", verdictOnBase, null)],
            AskedCriteria = new HashSet<string> { "C1", "C4" },
        };

    [Theory]
    [InlineData("am 3. Mai um 10 Uhr")]
    [InlineData(null)]
    public void A_criterion_asked_for_that_the_best_version_met_and_the_new_one_breaks_is_not_accepted(string? excerpt)
    {
        var broken = Finding("F9", FindingSource.Requirements, excerpt,
            excerpt is null ? FindingDisposition.Hint : FindingDisposition.Blocking, FindingImpact.Medium, "C4", missing: excerpt is null ? "Der Preis" : null);

        var result = AcceptanceRule.Decide(Criterion("met", broken));

        Assert.Equal(RoundDecision.Repair, result.Decision);
        Assert.Equal([broken], result.Regressions);
        Assert.Equal([broken], result.AgainstNew);
        Assert.Single(RevisionPlanRules.ForRepair(result, false).Changes);
        Assert.Equal(RoundDecision.Rejected, AcceptanceRule.Decide(Criterion("met", broken, repairUsed: true)).Decision);
    }

    [Theory]
    [InlineData("violated")]
    [InlineData("unclear")]
    [InlineData("not_judged")]
    public void A_violation_of_a_criterion_the_best_version_did_not_meet_only_counts_in_the_sum(string verdictOnBase)
    {
        var blocking = Finding("F9", FindingSource.Requirements, "am 3. Mai um 10 Uhr", FindingDisposition.Blocking, FindingImpact.High, "C4");

        var result = AcceptanceRule.Decide(Criterion(verdictOnBase, blocking));

        Assert.Equal(RoundDecision.Rejected, result.Decision);
        Assert.Empty(result.Regressions!);
    }

    [Fact]
    public void A_passage_both_versions_hold_never_breaks_a_met_criterion_for_the_new_one_alone()
    {
        var late = Finding("F9", FindingSource.Requirements, "Wir melden uns bald bei Ihnen.", FindingDisposition.Blocking, FindingImpact.High, "C4");

        var result = AcceptanceRule.Decide(Criterion("met", late));

        Assert.Equal(RoundDecision.Accepted, result.Decision);
        Assert.Equal([late], result.ForBoth);
    }

    [Theory]
    [InlineData(2, false, RoundDecision.Accepted)]
    [InlineData(3, false, RoundDecision.Repair)]
    [InlineData(5, true, RoundDecision.Rejected)]
    public void Several_fixed_requirements_never_pay_for_more_than_two_new_fact_points(int added, bool repairUsed, RoundDecision expected)
    {
        var fixedPoints = Enumerable.Range(1, 3)
            .Select(i => Finding($"F{i}", FindingSource.Requirements, "Ihr Termin ist verschoben.",
                FindingDisposition.Blocking, FindingImpact.High, $"C{i}"))
            .ToList();
        var status = fixedPoints.ToDictionary(f => f.Id, _ => FindingStatus.Resolved);
        var invented = Enumerable.Range(1, added).Select(i => $"Zusatz {i}: Dafür gab es eine eigene Urkunde.").ToList();
        var found = invented.Select((s, i) => Fact($"F{20 + i}", s)).ToArray();

        var result = AcceptanceRule.Decide(Recheck(Base, Revised + "\n\n" + string.Join("\n\n", invented), fixedPoints, status, found,
            repairUsed: repairUsed));

        Assert.Equal(expected, result.Decision);
    }

    private static (string Before, List<ReviewFinding> Earlier) Inventions(int count)
    {
        var sentences = Enumerable.Range(1, count)
            .Select(i => $"Erfunden Nummer {i}: der Verein hat dafür schon viele große Preise von weit her bekommen und gefeiert.")
            .ToList();
        return (Paragraphs(6, 22) + "\n\n" + string.Join(" ", sentences),
            [.. sentences.Select((s, i) => Finding($"F{i + 1}", FindingSource.Facts, s, checkPoint: true, sent: true))]);
    }

    [Theory]
    [InlineData(true, RoundDecision.Accepted)]
    [InlineData(false, RoundDecision.Rejected)]
    public void Sentences_the_writer_was_asked_to_take_out_do_not_count_as_lost_text(bool asked, RoundDecision expected)
    {
        var (before, earlier) = Inventions(8);
        if (!asked)
            earlier = [.. earlier.Select(f => f with { SentToWriter = false })];

        var result = AcceptanceRule.Decide(Recheck(before, Paragraphs(6, 22), earlier));

        Assert.Equal(expected, result.Decision);
        Assert.Equal(!asked, result.LostText);
    }

    [Fact]
    public void Text_lost_beside_the_sentences_asked_out_still_counts()
    {
        var (before, earlier) = Inventions(8);

        var result = AcceptanceRule.Decide(Recheck(before, Paragraphs(2, 22), earlier));

        Assert.True(result.LostText);
        Assert.Equal(RoundDecision.Rejected, result.Decision);
    }

    private static string Paragraphs(int count, int words) =>
        string.Join("\n\n", Enumerable.Range(0, count).Select(i => $"Absatz {i} " + Words(words - 2)));

    [Theory]
    [InlineData(10, "same", RoundDecision.Accepted)]
    [InlineData(7, "same", RoundDecision.Accepted)]
    [InlineData(6, "same", RoundDecision.Rejected)]
    [InlineData(6, "longer", RoundDecision.Rejected)]
    [InlineData(3, "shorter", RoundDecision.Accepted)]
    public void A_revision_that_loses_more_than_three_tenths_of_the_text_unasked_is_rejected_without_a_repair(int kept, string planned,
        RoundDecision expected)
    {
        var before = Paragraphs(10, 30) + "\n\nIhr Termin ist verschoben.";
        var after = Paragraphs(kept, 30) + "\n\nIhr Termin ist am 3. Mai.";

        var result = AcceptanceRule.Decide(Recheck(before, after, [Open], Fixed) with { PlannedLength = planned });

        Assert.Equal(expected, result.Decision);
        Assert.Equal(expected == RoundDecision.Rejected, result.LostText);
    }

    [Fact]
    public void A_small_text_may_change_by_a_few_words()
    {
        var before = Words(60) + "\n\nIhr Termin ist verschoben.";

        var result = AcceptanceRule.Decide(Recheck(before, Words(25) + "\n\nIhr Termin ist am 3. Mai.", [Open], Fixed));

        Assert.False(result.LostText);
    }

    [Theory]
    [InlineData(280, false)]
    [InlineData(150, true)]
    public void A_text_over_the_length_asked_for_may_shrink_down_to_it_and_not_far_below(int kept, bool lost)
    {
        var constraints = MaxWords(300, "höchstens 300 Wörter");
        var input = Recheck(Words(900), Words(kept), constraints: constraints) with { Length = constraints.Length };

        Assert.Equal(lost, AcceptanceRule.Decide(input).LostText);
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
