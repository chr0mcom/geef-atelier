using Geef.Atelier.Core.Configuration;
using Geef.Atelier.Core.Domain.Checks;
using Geef.Atelier.Core.Domain.FactCheck;
using Geef.Atelier.Core.Domain.Review;
using Geef.Atelier.Core.Domain.Writing;
using Geef.Atelier.Infrastructure.Pipeline.Review;
using static Geef.Atelier.Tests.Review.Roles.RolesTestKit;

namespace Geef.Atelier.Tests.Review.Pipeline;

/// <summary>
/// The sequence of review points of a real run of a short speech, replayed with invented wording through the ledger, the acceptance
/// rule and the stop rules: a first version with about eight points of the fact check, a second one that has nine earlier points
/// confirmed as fixed and two fact points left, one of them new, then a version below the length band and its repair. The second
/// version has to be adopted and delivered; the shorter ones not.
/// </summary>
public sealed class RoundSequenceReplayTests
{
    private static readonly DerivedLength Band = new(new LengthConstraint(LengthUnit.Words, 330, 450, "eine Rede von etwa 3 Minuten",
        LengthKind.FixedBand), "at 110–150 words a minute", "eine Rede von etwa 3 Minuten");

    private static readonly string[] Claims =
    [
        "Zum ersten Mal in der Geschichte unseres Vereins feiern wir so ein Fest.",
        "Unser Platzwart streicht jeden Morgen die Bänke am Spielfeldrand.",
        "Zahlreiche Helferinnen haben in diesem Jahr mit angepackt.",
        "Die neue Hecke hat er ganz allein gepflanzt.",
        "Jeden Sonntag bringt er frische Brötchen für die Jugend mit.",
        "Der Rasen gilt in der ganzen Region als der schönste.",
        "Seit vielen Jahren repariert er auch die Duschen im Umkleidehaus.",
        "Ohne ihn hätte kein einziges Heimspiel stattgefunden.",
    ];

    private const string KeptClaim = "Seit vielen Jahren repariert er auch die Duschen im Umkleidehaus.";
    private const string NewClaim = "Im Winter räumt er außerdem den Parkplatz vom Schnee.";
    private const string LaterClaim = "Die Vereinsfahne hat er eigenhändig geflickt.";
    private const string BluntTone = "Ihr wisst ja alle, warum wir hier sind.";
    private const string WeakEnd = "So, das war es dann auch schon.";

    private static string Speech(IReadOnlyList<string> passages, int words)
    {
        var text = string.Join("\n\n", passages);
        var missing = words - DraftCheckEvaluator.CountWords(text);
        var filler = new List<string>();
        for (var i = 1; missing > 0; i++)
        {
            var take = Math.Min(missing, 10);
            filler.Add(string.Join(' ', Enumerable.Range(0, take).Select(w => $"Dank{i}x{w}")));
            missing -= take;
        }
        return string.Join("\n\n", passages.Concat(filler));
    }

    private static IReadOnlyList<ReviewFinding> Facts(int round, params string[] quotes) => FindingAcceptance.FromFacts(
        [.. quotes.Select((q, i) => new FactFinding($"fact-{i}", FactFindingKind.Unsupported, q, "Das steht nirgends.", null, null, null,
            null, null, true, QuoteMatchKind.Exact))],
        FactCheckMode.Report, round);

    private static ReaderAnswer Reader(IReadOnlyList<ProposedReaderFinding> findings, params ProposedEarlierStatus[] earlier) =>
        new("partly", "Nett.", findings, earlier);

    private static void Record(ReviewLedger ledger, int iteration, string text, IReadOnlyList<ReviewFinding> facts, ReaderAnswer reader)
    {
        ledger.RecordChecks(iteration, FindingAcceptance.Checks(text, OrderConstraints.None, false, ledger.Rubric!.Length));
        ledger.RecordReview(Review(iteration, FindingSource.Checks, FindingAcceptance.FromChecks(
            FindingAcceptance.Checks(text, OrderConstraints.None, false, ledger.Rubric.Length), iteration), []));
        ledger.RecordReview(Review(iteration, FindingSource.Facts, facts, []));
        var requirements = FindingAcceptance.FromRequirements(
            new RequirementsAnswer([new ProposedVerdict("C1", "met", "Danke an unseren Platzwart für seine Arbeit.", null, null, "Ja.")], [], [], []),
            ledger.Rubric, text, new FactMaterial("Eine Rede, die unserem Platzwart dankt.", [], [], null, [], FactCheckScope.Full, null, null),
            true, iteration);
        ledger.RecordReview(Review(iteration, FindingSource.Requirements, requirements.Findings, requirements.Verdicts));
        var read = FindingAcceptance.FromReader(reader, ledger.Rubric, text, iteration);
        ledger.RecordReview(Review(iteration, FindingSource.Reader, read.Findings, []) with { Earlier = read.Earlier });
    }

    private static ReviewRecord Review(int iteration, FindingSource source, IReadOnlyList<ReviewFinding> findings,
        IReadOnlyList<CriterionVerdict> verdicts) =>
        new(iteration, source.ToString(), source, ReviewerState.Answered, "model", findings, verdicts,
            new Dictionary<string, FindingStatus>(), FindingCounters.None);

    private static RecheckResult Recheck(ReviewLedger ledger, int iteration)
    {
        var result = AcceptanceRule.Decide(ledger.RecheckInputFor(iteration) with { Length = Band.Band });
        ledger.CloseCheckRound(iteration, result);
        return result;
    }

    private static void Write(ReviewLedger ledger, int iteration, string text, RoundKind kind)
    {
        ledger.BeginRound(iteration, kind, ledger.WritingBase!.Text);
        ledger.RecordPlan(iteration, new RevisionPlan("Streichen.", [], [], [], PlanLengths.Same, Repair: kind == RoundKind.Repair));
        ledger.RecordVersion(iteration, text, null);
    }

    private static RoundPlan Next(ReviewLedger ledger, int iteration) => RoundPlanner.Decide(
        ledger.ToRoundState(iteration, TimeSpan.FromMinutes(2 * iteration), true), new ReviewOptions(), new StylePassOptions(), new DirectOptions());

    [Fact]
    public void The_clearly_better_second_version_is_adopted_and_delivered()
    {
        var ledger = Ledger();
        ledger.SetRubric(new ReviewRubric("Rede", "Rede", "Verein", "Dank sagen",
            [new ReviewCriterion("C1", CriterionKind.Explicit, "Die Rede dankt dem Platzwart.", "Platzwart dankt", CriterionSources.Advisor)],
            false, Band, [], [], RubricOrigin.Advisor));
        const string thanks = "Danke an unseren Platzwart für seine Arbeit.";
        var first = Speech([thanks, BluntTone, WeakEnd, .. Claims], 380);
        ledger.BeginRound(1, RoundKind.Draft, null);
        ledger.RecordVersion(1, first, null);
        Record(ledger, 1, first, Facts(1, Claims), Reader(
        [
            new ProposedReaderFinding("tone", BluntTone, null, "Das klingt gleichgültig.", "Herzlicher.", "medium", null),
            new ProposedReaderFinding("unconvincing", WeakEnd, null, "Der Schluss verpufft.", "Mit Dank enden.", "medium", null),
        ]));
        ledger.CloseCheckRound(1, null);
        Assert.Equal(8, ledger.ChampionFindings.Count(f => f.Source == FindingSource.Facts));
        var readerIds = ledger.ChampionFindings.Where(f => f.Source == FindingSource.Reader).Select(f => f.Id).ToList();
        Assert.Equal(NextStep.Revise, Next(ledger, 1).Next);
        ledger.MarkSentToWriter([.. ledger.ChampionFindings.Select(f => f.Id)]);

        var second = Speech([thanks, "Schön, dass ihr heute alle gekommen seid.", "Dir gilt unser herzlicher Dank.", KeptClaim, NewClaim], 360);
        Write(ledger, 2, second, RoundKind.Revision);
        Record(ledger, 2, second, Facts(2, KeptClaim, NewClaim),
            Reader([], [.. readerIds.Select(id => new ProposedEarlierStatus(id, "resolved", null))]));
        var accepted = Recheck(ledger, 2);

        Assert.Equal(RoundDecision.Accepted, accepted.Decision);
        Assert.Equal(9, accepted.Status.Count(s => s.Value == FindingStatus.Resolved));
        Assert.Contains(accepted.AgainstNew, f => f.Excerpt == NewClaim);
        Assert.Contains(accepted.Reasons, r => r.StartsWith("Score of open problems (lower is better): 8 for the best draft so far, 2 for the new one.",
            StringComparison.Ordinal));
        Assert.Equal(second, ledger.ChampionText);
        Assert.Equal([KeptClaim, NewClaim], ledger.ChampionFindings.Where(f => f.Source == FindingSource.Facts).Select(f => f.Excerpt));
        Assert.Equal(NextStep.Revise, Next(ledger, 2).Next);

        var shorter = Speech([thanks, "Schön, dass ihr heute alle gekommen seid.", "Dir gilt unser herzlicher Dank."], 319);
        Write(ledger, 3, shorter, RoundKind.Revision);
        Record(ledger, 3, shorter, Facts(3), Reader([]));
        var short3 = Recheck(ledger, 3);

        Assert.Equal(RoundDecision.Repair, short3.Decision);
        Assert.Equal([DraftCheckCodes.DerivedLength], short3.RegressedChecks);
        Assert.Equal(NextStep.Repair, Next(ledger, 3).Next);

        var repaired = Speech([thanks, "Schön, dass ihr heute alle gekommen seid.", "Dir gilt unser herzlicher Dank.", LaterClaim], 322);
        Write(ledger, 4, repaired, RoundKind.Repair);
        Record(ledger, 4, repaired, Facts(4, LaterClaim), Reader([]));
        var short4 = Recheck(ledger, 4);

        Assert.Equal(RoundDecision.Rejected, short4.Decision);
        Assert.Equal(second, ledger.ChampionText);
        var end = Next(ledger, 4);
        Assert.Equal((NextStep.StylePass, (ReviewStopReason?)ReviewStopReason.MaxVersions), (end.Next, end.Stop));
        Assert.Equal(2, ledger.Champion!.Version);
    }

    [Fact]
    public void A_version_with_more_fact_points_than_the_first_is_not_adopted()
    {
        var ledger = Ledger();
        ledger.SetRubric(new ReviewRubric("Rede", "Rede", "Verein", "Dank sagen", [], false, Band, [], [], RubricOrigin.Advisor));
        var first = Speech([Claims[0]], 380);
        ledger.BeginRound(1, RoundKind.Draft, null);
        ledger.RecordVersion(1, first, null);
        Record(ledger, 1, first, Facts(1, Claims[0]), Reader([]));
        ledger.CloseCheckRound(1, null);

        var second = Speech([NewClaim, LaterClaim], 380);
        Write(ledger, 2, second, RoundKind.Revision);
        Record(ledger, 2, second, Facts(2, NewClaim, LaterClaim), Reader([]));

        Assert.Equal(RoundDecision.Repair, Recheck(ledger, 2).Decision);
        Assert.Equal(first, ledger.ChampionText);
    }

    private static void Requirements(ReviewLedger ledger, int iteration, string text, ProposedVerdict verdict, params FactFinding[] facts)
    {
        ledger.RecordChecks(iteration, FindingAcceptance.Checks(text, OrderConstraints.None, false, null));
        ledger.RecordReview(Review(iteration, FindingSource.Facts, FindingAcceptance.FromFacts(facts, FactCheckMode.Report, iteration), []));
        var requirements = FindingAcceptance.FromRequirements(new RequirementsAnswer([verdict], [], [], []), ledger.Rubric!, text,
            new FactMaterial("Die Rede nennt den Treffpunkt.", [], [], null, [], FactCheckScope.Full, null, null), true, iteration);
        ledger.RecordReview(Review(iteration, FindingSource.Requirements, requirements.Findings, requirements.Verdicts));
    }

    private static ReviewLedger MeetingPlaceLedger()
    {
        var ledger = Ledger();
        ledger.SetRubric(new ReviewRubric("Rede", "Rede", "Verein", "Einladen",
            [new ReviewCriterion("C1", CriterionKind.Explicit, "Die Rede nennt den Treffpunkt.", "nennt den Treffpunkt", CriterionSources.Advisor)],
            false, null, [], [], RubricOrigin.Advisor));
        return ledger;
    }

    [Fact]
    public void A_first_version_with_clean_facts_that_misses_a_requirement_is_replaced_by_one_that_meets_it()
    {
        var ledger = MeetingPlaceLedger();
        var first = Speech([BluntTone], 60);
        ledger.BeginRound(1, RoundKind.Draft, null);
        ledger.RecordVersion(1, first, null);
        Requirements(ledger, 1, first, new ProposedVerdict("C1", "violated", null, null, "Der Treffpunkt", "Er fehlt."));
        ledger.CloseCheckRound(1, null);

        var second = Speech(["Wir treffen uns am Vereinshaus.", NewClaim], 60);
        Write(ledger, 2, second, RoundKind.Revision);
        Requirements(ledger, 2, second, new ProposedVerdict("C1", "met", "Wir treffen uns am Vereinshaus.", null, null, "Ja."),
            new FactFinding("fact-0", FactFindingKind.Unsupported, NewClaim, "Das steht nirgends.", null, null, null, null, null, true,
                QuoteMatchKind.Exact));

        Assert.Equal(RoundDecision.Accepted, AcceptanceRule.Decide(ledger.RecheckInputFor(2)).Decision);
    }

    [Fact]
    public void A_paraphrased_violation_of_a_met_requirement_leads_to_a_repair_that_names_it()
    {
        var ledger = MeetingPlaceLedger();
        var first = Speech(["Wir treffen uns am Vereinshaus.", BluntTone], 60);
        ledger.BeginRound(1, RoundKind.Draft, null);
        ledger.RecordVersion(1, first, null);
        Requirements(ledger, 1, first, new ProposedVerdict("C1", "met", "Wir treffen uns am Vereinshaus.", null, null, "Ja."),
            new FactFinding("fact-0", FactFindingKind.Unsupported, BluntTone, "Das steht nirgends.", null, null, null, null, null, true,
                QuoteMatchKind.Exact));
        ledger.CloseCheckRound(1, null);

        var second = Speech([WeakEnd], 60);
        Write(ledger, 2, second, RoundKind.Revision);
        Requirements(ledger, 2, second,
            new ProposedVerdict("C1", "violated", null, "Der Ort des Treffens wird verschwiegen.", null, "Der Treffpunkt ist weg."));
        var result = Recheck(ledger, 2);

        Assert.Equal(RoundDecision.Repair, result.Decision);
        var change = Assert.Single(RevisionPlanRules.ForRepair(ledger.WritingBase!.Recheck!, false).Changes);
        Assert.Equal("Der Treffpunkt ist weg.", change.Do);
        Assert.NotEmpty(change.Because);
        Assert.Equal(first, ledger.ChampionText);
    }
}
