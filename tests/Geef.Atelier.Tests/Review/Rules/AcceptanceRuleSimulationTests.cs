using Geef.Atelier.Core.Domain.Checks;
using Geef.Atelier.Core.Domain.Review;
using Xunit.Abstractions;

namespace Geef.Atelier.Tests.Review.Rules;

/// <summary>
/// Simulated recheck rounds against the pure acceptance rule: a truly better revision has to be taken mostly, a worse one rarely.
/// The error rates of the reviewers are assumptions until they are measured on real runs.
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

            var first = Check(random, planned, realRegression: !better, repairUsed: false, attempt: 1);
            if (first == RoundDecision.Accepted)
            {
                atOnce++;
                continue;
            }
            if (first != RoundDecision.Repair)
                continue;

            var stillBroken = !better && random.NextDouble() >= RepairRemovesRegression;
            if (Check(random, planned, stillBroken, repairUsed: true, attempt: 2) == RoundDecision.Accepted)
                afterRepair++;
        }
        return ((double)atOnce / Rounds, (double)(atOnce + afterRepair) / Rounds);
    }

    private static RoundDecision Check(Random random, List<PlannedFinding> planned, bool realRegression, bool repairUsed, int attempt)
    {
        const string intro = "Guten Tag, hier kommt der Plan für die Woche.";
        var changedParagraph = $"Neu geschriebener Absatz im Durchgang {attempt}.";
        var before = string.Join("\n\n", planned.Select(f => f.Before).Prepend(intro));
        var after = string.Join("\n\n", planned.Select(f => f.Fixed ? f.After : f.Before).Prepend(intro).Append(changedParagraph));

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

        return AcceptanceRule.Decide(new RecheckInput(before, after, NoChecks(), NoChecks(),
            [.. planned.Select(f => f.AsFinding())], reported, found, ReviewRuleTestData.AllAnswered, repairUsed)).Decision;
    }

    private static IReadOnlyList<DraftCheckResult> NoChecks() =>
        [new DraftCheckResult(DraftCheckCodes.Empty, true, true, "The text has words.", null)];
}
