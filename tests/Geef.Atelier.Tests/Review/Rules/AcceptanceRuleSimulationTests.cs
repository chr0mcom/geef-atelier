using Geef.Atelier.Core.Domain.Checks;
using Geef.Atelier.Core.Domain.Review;
using Xunit.Abstractions;

namespace Geef.Atelier.Tests.Review.Rules;

/// <summary>
/// Simulated recheck rounds against the pure acceptance rule: a truly better revision has to be taken mostly, a worse one rarely.
/// The fact check reports points about almost every version, also small new ones in rewritten passages. The error rates of the
/// reviewers are assumptions until they are measured on real runs.
/// </summary>
public sealed class AcceptanceRuleSimulationTests(ITestOutputHelper output)
{
    private const int Rounds = 10_000;
    private const int Seed = 20_261_128;
    private const int MostPlannedFindings = 4;

    private const double WriterFixes = 0.8;
    private const double FinderSeesTheFix = 0.85;
    private const double FinderConfirmsWhatWasNotFixed = 0.05;
    private const double SpuriousSeriousFinding = 0.10;
    private const double SpuriousRegression = 0.05;
    private const double RealRegressionSeen = 0.8;
    private const double RepairRemovesRegression = 0.8;
    private const int MostFactPoints = 8;
    private const double WriterFixesAFact = 0.8;
    private const double NewSmallFactPoint = 0.4;
    private const double MoreFactsSeen = 0.8;

    private sealed class PlannedFinding(int index, FindingSource source, bool blocking)
    {
        public string Id => $"F{index + 1}";
        public FindingSource Source => source;
        public bool Blocking => blocking;
        public string Before => $"Stelle {index} sagt noch das Falsche über den Ablauf.";
        public string After => $"Stelle {index} sagt jetzt das Richtige über den Ablauf.";
        public bool Fixed { get; set; }

        public ReviewFinding AsFinding() => ReviewRuleTestData.Finding(Id, source, Before,
            blocking ? FindingDisposition.Blocking : FindingDisposition.Hint, blocking ? FindingImpact.High : FindingImpact.Medium,
            source == FindingSource.Requirements ? $"C{index + 1}" : null);
    }

    [Fact]
    public void A_truly_better_revision_is_mostly_taken()
    {
        var taken = Simulate(better: true);

        output.WriteLine($"better: taken at once {taken.AtOnce:P1}, taken at all {taken.AtAll:P1}");
        Assert.True(taken.AtAll >= 0.65, $"Only {taken.AtAll:P1} of the better revisions were taken.");
    }

    [Fact]
    public void A_worse_revision_is_rarely_taken()
    {
        var taken = Simulate(better: false);

        output.WriteLine($"worse: taken at once {taken.AtOnce:P1}, taken at all {taken.AtAll:P1}");
        Assert.True(taken.AtAll <= 0.10, $"{taken.AtAll:P1} of the worse revisions were taken.");
    }

    /// <summary>The case of a real run: many points of the fact check fixed, one new small one in a rewritten passage.</summary>
    [Fact]
    public void A_clearly_better_version_with_one_new_fact_point_is_always_taken()
    {
        var random = new Random(Seed);
        for (var round = 0; round < Rounds / 10; round++)
        {
            var claims = random.Next(3, MostFactPoints + 1);
            var fixedClaims = random.Next(2, claims + 1);

            var decision = Facts(claims, fixedClaims, added: 1, brokenCriterion: false);

            Assert.Equal(RoundDecision.Accepted, decision);
        }
    }

    [Fact]
    public void A_version_that_weighs_more_or_newly_breaks_a_criterion_is_never_taken()
    {
        var random = new Random(Seed);
        for (var round = 0; round < Rounds / 10; round++)
        {
            var claims = random.Next(1, MostFactPoints + 1);
            var fixedClaims = random.Next(0, claims + 1);

            var more = Facts(claims, fixedClaims, added: fixedClaims + 1 + random.Next(3), brokenCriterion: false);

            Assert.Equal(fixedClaims > 0 ? RoundDecision.Repair : RoundDecision.Rejected, more);
            Assert.Equal(RoundDecision.Repair, Facts(claims, fixedClaims, added: 0, brokenCriterion: true));
        }
    }

    /// <summary>The mirror case: one missing requirement is added and the rewritten text gets a few new fact points.</summary>
    [Fact]
    public void A_fixed_requirement_is_taken_with_few_new_fact_points_and_never_with_many()
    {
        var random = new Random(Seed);
        for (var round = 0; round < Rounds / 10; round++)
        {
            var added = random.Next(0, MostFactPoints + 1);

            var decision = FixedRequirement(added);

            Assert.Equal(added < AcceptanceRule.UnmetWeight, decision == RoundDecision.Accepted);
        }
    }

    private static RoundDecision FixedRequirement(int added)
    {
        var fresh = Enumerable.Range(1, added).Select(i => $"Neue Angabe Nummer {i} kennt das Material nicht.").ToList();
        const string before = "Der Gruß steht am Anfang.";
        var after = string.Join("\n\n", fresh.Prepend("Wir treffen uns um 10 Uhr.").Prepend(before));
        var missing = ReviewRuleTestData.Finding("F1", FindingSource.Requirements, null, FindingDisposition.Blocking, FindingImpact.High,
            "C1", missing: "Uhrzeit");
        var found = fresh.Select((s, i) => ReviewRuleTestData.Finding($"F{50 + i}", FindingSource.Facts, s, impact: FindingImpact.High,
            checkPoint: true)).ToList();

        return AcceptanceRule.Decide(new RecheckInput(before, after, NoChecks(), NoChecks(), [missing],
            new Dictionary<string, FindingStatus> { ["F1"] = FindingStatus.Resolved }, found, ReviewRuleTestData.AllAnswered, false,
            [new CriterionVerdict("C1", "met", null)], null, ReviewRuleTestData.AllAnswered,
            [new CriterionVerdict("C1", "violated", null)], new HashSet<string> { "C1" })).Decision;
    }

    private static RoundDecision Facts(int claims, int fixedClaims, int added, bool brokenCriterion)
    {
        var sentences = Enumerable.Range(1, claims).Select(i => $"Behauptung Nummer {i} steht ohne Beleg im Text.").ToList();
        var fresh = Enumerable.Range(1, added).Select(i => $"Neue Angabe Nummer {i} kennt das Material nicht.").ToList();
        var broken = "Der Beitrag entfällt in diesem Jahr.";
        var before = string.Join("\n\n", sentences);
        var after = string.Join("\n\n", sentences.Select((s, i) => i < fixedClaims ? $"Absatz {i + 1} ist jetzt belegt." : s)
            .Concat(fresh).Concat(brokenCriterion ? [broken] : []));
        var found = fresh.Select((s, i) => ReviewRuleTestData.Finding($"F{50 + i}", FindingSource.Facts, s, impact: FindingImpact.High,
                checkPoint: true))
            .Concat(brokenCriterion
                ? [ReviewRuleTestData.Finding("F90", FindingSource.Requirements, broken, FindingDisposition.Blocking, FindingImpact.High, "C1")]
                : [])
            .ToList();

        return AcceptanceRule.Decide(new RecheckInput(before, after, NoChecks(), NoChecks(),
            [.. sentences.Select((s, i) => ReviewRuleTestData.Finding($"F{i + 1}", FindingSource.Facts, s, checkPoint: true))],
            new Dictionary<string, FindingStatus>(), found, ReviewRuleTestData.AllAnswered, false,
            [new CriterionVerdict("C1", brokenCriterion ? "violated" : "met", null)], null, ReviewRuleTestData.AllAnswered,
            [new CriterionVerdict("C1", "met", null)], new HashSet<string> { "C1" })).Decision;
    }

    private static (double AtOnce, double AtAll) Simulate(bool better)
    {
        var random = new Random(Seed);
        int atOnce = 0, afterRepair = 0;
        for (var round = 0; round < Rounds; round++)
        {
            var planned = Enumerable.Range(0, random.Next(1, MostPlannedFindings + 1))
                .Select(i => random.NextDouble() < 0.5
                    ? new PlannedFinding(i, FindingSource.Requirements, blocking: true)
                    : new PlannedFinding(i, FindingSource.Reader, blocking: false))
                .ToList();
            if (better)
                planned.ForEach(f => f.Fixed = random.NextDouble() < WriterFixes);
            var claims = Enumerable.Range(0, random.Next(0, MostFactPoints + 1))
                .Select(i => (Index: i, Fixed: better && random.NextDouble() < WriterFixesAFact))
                .ToList();

            var first = Check(random, planned, claims, realRegression: !better, repairUsed: false, attempt: 1);
            if (first == RoundDecision.Accepted)
            {
                atOnce++;
                continue;
            }
            if (first != RoundDecision.Repair)
                continue;

            var stillBroken = !better && random.NextDouble() >= RepairRemovesRegression;
            if (Check(random, planned, claims, stillBroken, repairUsed: true, attempt: 2) == RoundDecision.Accepted)
                afterRepair++;
        }
        return ((double)atOnce / Rounds, (double)(atOnce + afterRepair) / Rounds);
    }

    private static RoundDecision Check(Random random, List<PlannedFinding> planned, List<(int Index, bool Fixed)> claims,
        bool realRegression, bool repairUsed, int attempt)
    {
        const string intro = "Guten Tag, hier kommt der Plan für die Woche.";
        var changedParagraph = $"Neu geschriebener Absatz im Durchgang {attempt}.";
        var smallClaim = $"Beiläufig steht hier eine neue Kleinigkeit im Durchgang {attempt}.";
        static string Claim(int i) => $"Angabe {i} kennt das Material nicht.";
        var before = string.Join("\n\n", planned.Select(f => f.Before).Concat(claims.Select(c => Claim(c.Index))).Prepend(intro));
        var inventedMore = realRegression && claims.Count > 0 && random.NextDouble() < MoreFactsSeen;
        var small = !realRegression && random.NextDouble() < NewSmallFactPoint;
        var after = string.Join("\n\n", planned.Select(f => f.Fixed ? f.After : f.Before)
            .Concat(claims.Select(c => c.Fixed ? $"Absatz zu Angabe {c.Index} ist belegt." : Claim(c.Index)))
            .Prepend(intro).Append(changedParagraph).Append(smallClaim));

        var reported = planned.ToDictionary(f => f.Id,
            f => random.NextDouble() < (f.Fixed ? FinderSeesTheFix : FinderConfirmsWhatWasNotFixed)
                ? FindingStatus.Resolved
                : FindingStatus.StillThere);

        var found = new List<ReviewFinding>();
        if (random.NextDouble() < SpuriousSeriousFinding)
            found.Add(ReviewRuleTestData.Finding("F90", FindingSource.Reader, changedParagraph, impact: FindingImpact.High));
        if (random.NextDouble() < SpuriousRegression || realRegression && random.NextDouble() < RealRegressionSeen)
        {
            found.Add(ReviewRuleTestData.Finding("F91", FindingSource.Requirements, changedParagraph,
                FindingDisposition.Blocking, FindingImpact.High, "C9"));
        }

        if (small || inventedMore)
        {
            found.Add(ReviewRuleTestData.Finding("F92", FindingSource.Facts, smallClaim, impact: FindingImpact.High, checkPoint: true));
        }
        var earlier = planned.Select(f => f.AsFinding())
            .Concat(claims.Select(c => ReviewRuleTestData.Finding($"F{40 + c.Index}", FindingSource.Facts, Claim(c.Index), checkPoint: true)))
            .ToList();
        CriterionVerdict[] metBefore = [new CriterionVerdict("C9", "met", null)];

        return AcceptanceRule.Decide(new RecheckInput(before, after, NoChecks(), NoChecks(),
            earlier, reported, found, ReviewRuleTestData.AllAnswered, repairUsed, BaseVerdicts: metBefore)).Decision;
    }

    private static IReadOnlyList<DraftCheckResult> NoChecks() =>
        [new DraftCheckResult(DraftCheckCodes.Empty, true, true, "The text has words.", null)];
}
