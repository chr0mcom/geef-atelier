using Geef.Atelier.Core.Domain.Checks;
using Geef.Atelier.Core.Domain.FactCheck;
using Geef.Atelier.Core.Domain.Review;
using Geef.Atelier.Core.Domain.Writing;
using static Geef.Atelier.Tests.Review.Rules.ReviewRuleTestData;

namespace Geef.Atelier.Tests.Review.Rules;

public sealed class FindingAcceptanceTests
{
    private const string Text =
        "Sehr geehrte Frau Sommer,\n\nIhr neuer Termin ist am **3. Mai um 10 Uhr** in Raum 204.\n\n"
        + "Die Teilnahme kostet 40 Euro.\n\nMit freundlichen Grüßen\nNora Weber";

    private static readonly FactMaterial Request = Material(
        "Schreibe Frau Sommer den neuen Termin. Nenne keine Preise. Erwähne den Parkplatz hinter dem Haus.",
        [new FactSource("S1", "notiz.md", "Der Aufzug ist am 3. Mai wegen Wartung außer Betrieb.")]);

    private static ReviewRubric Standard => Rubric(
        Asked("C1", "Der Termin steht drin."),
        Asked("C2", "Keine Preise.", forbids: true),
        Asked("C3", "Der Parkplatz wird erwähnt."),
        Expected("C4", "Der Betreff nennt den Anlass."));

    private static RequirementsOutcome Judge(IReadOnlyList<ProposedVerdict>? verdicts = null,
        IReadOnlyList<ProposedExtraRequirement>? extra = null, IReadOnlyList<ProposedCoverageGap>? coverage = null,
        IReadOnlyList<ProposedEarlierStatus>? earlier = null, bool files = true, ReviewRubric? rubric = null) =>
        FindingAcceptance.FromRequirements(new RequirementsAnswer(verdicts ?? [], extra ?? [], coverage ?? [], earlier ?? []),
            rubric ?? Standard, Text, Request, files, 1);

    private static ProposedVerdict Verdict(string id, string verdict, string? evidence = null, string? quote = null, string? missing = null) =>
        new(id, verdict, evidence, quote, missing, "Begründung.");

    [Fact]
    public void An_extra_entry_that_only_repeats_the_length_code_checks_is_left_out()
    {
        const string text = "Liebe Gäste, schön, dass ihr da seid.";
        var length = new DerivedLength(new LengthConstraint(LengthUnit.Words, 330, 450, "eine Rede von etwa 3 Minuten",
            LengthKind.FixedBand), "at 110–150 words a minute", "eine Rede von etwa 3 Minuten");
        var rubric = new ReviewRubric("Rede", null, "Gäste", "Dank", [], false, length, [], [], RubricOrigin.Advisor);
        var extra = new[] { new ProposedExtraRequirement("eine Rede von etwa 3 Minuten", "Liebe Gäste", null, "Viel zu kurz.") };

        var outcome = FindingAcceptance.FromRequirements(new RequirementsAnswer([], extra, [], []), rubric, text,
            Material("Bitte eine Rede von etwa 3 Minuten."), true, 1);

        Assert.Empty(outcome.Findings);
        Assert.Empty(outcome.Rubric.Criteria);
    }

    [Fact]
    public void Checks_add_the_derived_length_which_never_blocks()
    {
        var length = new DerivedLength(new LengthConstraint(LengthUnit.Words, 330, 450, "drei Minuten"), "at 110–150 words a minute", "drei Minuten");

        var results = FindingAcceptance.Checks(Words(100), OrderConstraints.None, false, length);
        var derived = results.Single(r => r.Code == DraftCheckCodes.DerivedLength);
        var finding = Assert.Single(FindingAcceptance.FromChecks(results, 1));

        Assert.False(derived.Passed);
        Assert.False(derived.Blocking);
        Assert.Contains("taken as 330–450 words at 110–150 words a minute", derived.Message);
        Assert.Contains("Extend it", derived.Message);
        Assert.Equal((FindingDisposition.Hint, FindingImpact.High), (finding.Disposition, finding.Impact));
        Assert.True(FindingAcceptance.Checks(Words(390), OrderConstraints.None, false, length).Last().Passed);
    }

    [Fact]
    public void A_failed_blocking_check_blocks_and_passed_checks_give_no_finding()
    {
        var constraints = OrderConstraints.None with
        {
            RequiredTerms = [new TermRule("Parkplatz", "Erwähne den Parkplatz"), new TermRule("Aufzug", "Erwähne den Parkplatz")],
        };

        var findings = FindingAcceptance.FromChecks(FindingAcceptance.Checks(Text, constraints, false, null), 1);

        Assert.Equal(2, findings.Count);
        Assert.All(findings, f => Assert.Equal(FindingDisposition.Blocking, f.Disposition));
        Assert.All(findings, f => Assert.Null(f.Excerpt));
        Assert.Equal(2, findings.Select(f => f.Fingerprint).Distinct().Count());
        Assert.All(findings, f => Assert.Equal(ReviewFinding.UnassignedId, f.Id));
    }

    [Fact]
    public void The_fingerprint_of_a_check_does_not_change_with_the_text()
    {
        var constraints = MaxWords(10, "höchstens 10 Wörter");

        var first = FindingAcceptance.FromChecks(FindingAcceptance.Checks(Words(40), constraints, false, null), 1);
        var second = FindingAcceptance.FromChecks(FindingAcceptance.Checks(Words(60), constraints, false, null), 2);

        Assert.Equal(first.Single().Fingerprint, second.Single().Fingerprint);
    }

    private static FactFinding Fact(FactFindingKind kind, bool blocking, MaterialPart? from = null, string? text = "Die Teilnahme kostet 40 Euro") =>
        new("f1", kind, text, "Steht nirgends.", kind == FactFindingKind.Instruction ? "Nenne keine Preise" : null,
            kind == FactFindingKind.Superseded ? "Die Teilnahme ist kostenlos" : null, null, null, null, blocking, QuoteMatchKind.Exact, from);

    [Theory]
    [InlineData(FactCheckMode.On, true, FindingDisposition.Blocking, false)]
    [InlineData(FactCheckMode.On, false, FindingDisposition.Hint, false)]
    [InlineData(FactCheckMode.Report, true, FindingDisposition.Hint, true)]
    [InlineData(FactCheckMode.Report, false, FindingDisposition.Hint, false)]
    public void Fact_findings_block_in_mode_on_and_become_check_points_in_mode_report(FactCheckMode mode, bool blocking,
        FindingDisposition disposition, bool checkPoint)
    {
        var finding = Assert.Single(FindingAcceptance.FromFacts([Fact(FactFindingKind.Unsupported, blocking)], mode, 1));

        Assert.Equal(disposition, finding.Disposition);
        Assert.Equal(checkPoint, finding.CheckPoint);
        Assert.Equal(FindingSource.Facts, finding.Source);
        Assert.Equal(FactFindingMetadata.UnsupportedCode, finding.Code);
        Assert.StartsWith("facts:fact.unsupported:", finding.Fingerprint);
    }

    [Theory]
    [InlineData(FactCheckMode.Off)]
    [InlineData(FactCheckMode.Shadow)]
    public void Fact_findings_of_the_other_modes_never_reach_the_ledger(FactCheckMode mode) =>
        Assert.Empty(FindingAcceptance.FromFacts([Fact(FactFindingKind.Unsupported, true)], mode, 1));

    [Fact]
    public void A_conflict_between_files_and_a_finding_without_a_passage_are_no_findings_of_the_text()
    {
        var findings = FindingAcceptance.FromFacts(
            [Fact(FactFindingKind.SourceConflict, false), Fact(FactFindingKind.Unsupported, true, text: null)], FactCheckMode.On, 1);

        Assert.Empty(findings);
    }

    [Fact]
    public void A_fact_finding_carries_the_instruction_but_never_a_passage_looked_up_on_the_web()
    {
        var findings = FindingAcceptance.FromFacts(
        [
            Fact(FactFindingKind.Instruction, true),
            Fact(FactFindingKind.Superseded, false, MaterialPart.LookedUp),
            Fact(FactFindingKind.Superseded, true, MaterialPart.Files),
        ], FactCheckMode.On, 1);

        Assert.Equal(["Nenne keine Preise", null, "Die Teilnahme ist kostenlos"], findings.Select(f => f.Excerpt2));
    }

    [Fact]
    public void Every_criterion_gets_exactly_one_verdict_and_a_missing_one_is_not_judged()
    {
        var outcome = Judge(
        [
            Verdict("C1", "met", evidence: "Ihr neuer Termin ist am 3. Mai um 10 Uhr"),
            Verdict("C9", "violated", quote: "Die Teilnahme kostet 40 Euro."),
            Verdict("[C2]", "met"),
            Verdict("C2", "violated", quote: "Die Teilnahme kostet 40 Euro."),
            Verdict("C4", "perhaps"),
        ]);

        Assert.Equal(["met", "violated", "not_judged", "not_judged"], outcome.Verdicts.Select(v => v.Verdict));
        Assert.Equal("Ihr neuer Termin ist am **3. Mai um 10 Uhr**", outcome.Verdicts[0].EvidenceExcerpt);
        Assert.Equal("C2", Assert.Single(outcome.Findings).CriterionId);
    }

    [Theory]
    [InlineData("C1", "Ihr neuer Termin ist am 3. Mai", "met")]
    [InlineData("C1", null, "not_judged")]
    [InlineData("C1", "  ", "not_judged")]
    [InlineData("C1", "Der Termin wurde auf nächste Woche verschoben worden", "not_judged")]
    [InlineData("C1", "Ihr neuer Termin ist am 4. Mai", "not_judged")]
    [InlineData("C2", null, "met")]
    [InlineData("C2", "erfundenes Zitat, das nirgends steht", "met")]
    public void Met_counts_without_a_found_passage_only_for_a_prohibition(string id, string? evidence, string expected)
    {
        var outcome = Judge([Verdict(id, "met", evidence: evidence)]);

        Assert.Equal(expected, outcome.Verdicts.Single(v => v.CriterionId == id).Verdict);
        Assert.Empty(outcome.Findings);
    }

    [Fact]
    public void A_violated_asked_criterion_blocks_with_a_found_passage_or_with_what_is_missing()
    {
        var outcome = Judge(
        [
            Verdict("C2", "violated", quote: "Die Teilnahme kostet 40 €uro", missing: null),
            Verdict("C3", "violated", missing: "Der Hinweis auf den Parkplatz hinter dem Haus."),
        ]);

        var missing = Assert.Single(outcome.Findings, f => f.CriterionId == "C3");
        Assert.Equal(FindingDisposition.Blocking, missing.Disposition);
        Assert.Null(missing.Excerpt);
        Assert.Equal("requirements:C3", missing.Fingerprint);
        var unfound = Assert.Single(outcome.Findings, f => f.CriterionId == "C2");
        Assert.Equal(FindingDisposition.Unverified, unfound.Disposition);
        Assert.Equal("not_judged", outcome.Verdicts.Single(v => v.CriterionId == "C2").Verdict);
        Assert.Equal(1, outcome.Counters.Unverified);
    }

    [Fact]
    public void Without_the_files_something_missing_is_only_a_hint_but_a_found_passage_still_blocks()
    {
        var outcome = Judge(
        [
            Verdict("C2", "violated", quote: "Die Teilnahme kostet 40 Euro."),
            Verdict("C3", "violated", missing: "Der Parkplatz."),
        ], files: false);

        Assert.Equal(FindingDisposition.Blocking, outcome.Findings.Single(f => f.CriterionId == "C2").Disposition);
        var hint = outcome.Findings.Single(f => f.CriterionId == "C3");
        Assert.Equal((FindingDisposition.Hint, FindingImpact.Medium), (hint.Disposition, hint.Impact));
    }

    [Fact]
    public void A_violated_expected_criterion_and_an_unclear_asked_one_are_hints()
    {
        var outcome = Judge(
        [
            Verdict("C4", "violated", missing: "Ein Betreff fehlt."),
            Verdict("C1", "unclear", quote: "gibt es nicht im Text"),
            Verdict("C2", "met"),
            Verdict("C3", "met", evidence: "in Raum 204"),
        ]);

        Assert.All(outcome.Findings, f => Assert.Equal((FindingDisposition.Hint, FindingImpact.Medium), (f.Disposition, f.Impact)));
        Assert.Equal(["requirement.unclear", "requirement.violated"], outcome.Findings.Select(f => f.Code));
        Assert.Equal("unclear", outcome.Verdicts[0].Verdict);
    }

    [Fact]
    public void An_extra_instruction_of_the_request_becomes_an_asked_criterion()
    {
        var outcome = Judge(extra:
        [
            new ProposedExtraRequirement("Nenne keine Preise.", "Die Teilnahme kostet 40 Euro.", null, "Es steht ein Preis drin."),
            new ProposedExtraRequirement("Duze die Kundin durchgehend.", "Ihr neuer Termin", null, "Nicht verlangt."),
            new ProposedExtraRequirement("Der Aufzug ist am 3. Mai wegen Wartung außer Betrieb.", null, "Der Aufzug.", "Aus der Datei."),
        ]);

        var added = Assert.Single(outcome.Rubric.Criteria, c => c.Source == CriterionSources.Reviewer);
        Assert.Equal("C5", added.Id);
        Assert.Equal(CriterionKind.Explicit, added.Kind);
        Assert.True(added.Forbids);
        var blocking = Assert.Single(outcome.Findings, f => f.Disposition == FindingDisposition.Blocking);
        Assert.Equal("C5", blocking.CriterionId);
        Assert.Equal(2, outcome.Findings.Count(f => f.Disposition == FindingDisposition.Unverified));
        Assert.Equal("violated", outcome.Verdicts.Single(v => v.CriterionId == "C5").Verdict);
    }

    [Fact]
    public void Extra_instructions_are_capped_and_not_added_twice()
    {
        var request = string.Join(' ', Enumerable.Range(1, 5).Select(i => $"Nenne Punkt {i} ganz am Anfang."));
        var extra = Enumerable.Range(1, 5)
            .Select(i => new ProposedExtraRequirement($"Nenne Punkt {i} ganz am Anfang.", null, $"Punkt {i}", "Fehlt."))
            .Append(new ProposedExtraRequirement("Nenne Punkt 1 ganz am Anfang.", null, "Punkt 1", "Fehlt."))
            .ToList();

        var outcome = FindingAcceptance.FromRequirements(new RequirementsAnswer([], extra, [], []), Rubric(), Text, Material(request), true, 1);
        var again = FindingAcceptance.FromRequirements(new RequirementsAnswer([], extra.Take(1).ToList(), [], []), outcome.Rubric, Text,
            Material(request), true, 2);

        Assert.Equal(3, outcome.Rubric.Criteria.Count);
        Assert.Equal(2, outcome.Counters.OverCap);
        Assert.Equal(1, outcome.Counters.Dropped);
        Assert.Equal(3, again.Rubric.Criteria.Count);
        Assert.Empty(again.Findings);
    }

    [Fact]
    public void Coverage_needs_a_passage_of_the_material_and_is_a_hint_about_both_versions()
    {
        var outcome = Judge(coverage:
        [
            new ProposedCoverageGap("Der Aufzug ist am 3. Mai wegen Wartung außer Betrieb.", "Der Hinweis zum Aufzug fehlt."),
            new ProposedCoverageGap("Die Heizung fällt im ganzen Mai aus.", "Erfunden."),
        ]);

        var hint = Assert.Single(outcome.Findings, f => f.Disposition == FindingDisposition.Hint);
        Assert.Equal(ReviewFindingCodes.Coverage, hint.Code);
        Assert.Null(hint.Excerpt);
        Assert.Contains("Aufzug", hint.Missing);
        Assert.Single(outcome.Findings, f => f.Disposition == FindingDisposition.Unverified);
    }

    [Fact]
    public void Only_usable_statements_about_earlier_findings_count()
    {
        var outcome = Judge(earlier:
        [
            new ProposedEarlierStatus("F1", "resolved", null),
            new ProposedEarlierStatus("F2", "still_there", "Die Teilnahme kostet 40 Euro."),
            new ProposedEarlierStatus("F3", "still_there", "steht nicht im Text und nirgends"),
            new ProposedEarlierStatus("F4", "still_there", null, "Der Parkplatz."),
            new ProposedEarlierStatus("F5", "fixed", null),
            new ProposedEarlierStatus("C1", "resolved", null),
            new ProposedEarlierStatus("F2", "resolved", null),
        ]);

        Assert.Equal(new Dictionary<string, FindingStatus>
        {
            ["F1"] = FindingStatus.Resolved,
            ["F2"] = FindingStatus.StillThere,
            ["F4"] = FindingStatus.StillThere,
        }, outcome.Earlier);
    }

    private static ProposedReaderFinding Problem(string kind, string quote, string impact = "low", string? criterion = null,
        string? quote2 = null) => new(kind, quote, quote2, $"Problem bei {quote}", "Umstellen.", impact, criterion);

    private static ReaderOutcome Read(params ProposedReaderFinding[] findings) =>
        FindingAcceptance.FromReader(new ReaderAnswer("Partly", "Hm. Wann noch mal?", findings, []), Standard, Text, 1);

    [Fact]
    public void The_reader_never_blocks_and_contradictions_and_criteria_are_serious()
    {
        var outcome = Read(
            Problem("contradiction", "Die Teilnahme kostet 40 Euro.", quote2: "in Raum 204"),
            Problem("gap", "Ihr neuer Termin ist am 3. Mai", criterion: "C1"),
            Problem("tone", "Mit freundlichen Grüßen", impact: "medium", criterion: "C17"),
            Problem("nonsense", "Sehr geehrte Frau Sommer", impact: "enormous"));

        Assert.All(outcome.Findings, f => Assert.Equal(FindingDisposition.Hint, f.Disposition));
        Assert.Equal([FindingImpact.High, FindingImpact.High, FindingImpact.Medium, FindingImpact.Medium], outcome.Findings.Select(f => f.Impact));
        Assert.Equal("in Raum 204", outcome.Findings[0].Excerpt2);
        Assert.Null(outcome.Findings[2].CriterionId);
        Assert.Equal("reader.unclear", outcome.Findings[3].Code);
        Assert.Equal("partly", outcome.WouldAct);
    }

    [Fact]
    public void Reader_findings_are_capped_and_unfound_quotes_are_only_counted()
    {
        var quotes = new[] { "Sehr geehrte Frau Sommer", "Ihr neuer Termin", "in Raum 204", "Die Teilnahme kostet", "Mit freundlichen Grüßen", "Nora Weber" };
        var outcome = Read([Problem("gap", "Ein Satz, den es nicht gibt, weit und breit"), .. quotes.Select(q => Problem("gap", q)), Problem("gap", "Nora Weber")]);

        Assert.Equal(FindingAcceptance.MaxReaderFindings, outcome.Findings.Count(f => f.Disposition == FindingDisposition.Hint));
        Assert.Equal(1, outcome.Counters.Unverified);
        Assert.Equal(1, outcome.Counters.OverCap);
        Assert.Equal(1, outcome.Counters.Dropped);
        Assert.Null(outcome.Findings.Single(f => f.Disposition == FindingDisposition.Unverified).Excerpt);
    }

    [Fact]
    public void No_reviewer_has_to_find_anything()
    {
        Assert.Empty(Judge().Findings);
        Assert.Empty(Read().Findings);
        Assert.All(Judge().Verdicts, v => Assert.Equal(CriterionVerdictValues.NotJudged, v.Verdict));
    }
}
