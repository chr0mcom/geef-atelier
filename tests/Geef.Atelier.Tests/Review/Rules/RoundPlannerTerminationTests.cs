using Geef.Atelier.Core.Configuration;
using Geef.Atelier.Core.Domain.Review;
using Geef.Atelier.Core.Domain.Review.Style;
using static Geef.Atelier.Tests.Review.Rules.ReviewRuleTestData;

namespace Geef.Atelier.Tests.Review.Rules;

/// <summary>
/// The loop ends for every sequence of states. The walk covers all sequences: after each iteration every combination of the flags is
/// tried, and sequences that lead to the same iteration, version count and next step are followed once, because the planner has no
/// memory of its own.
/// </summary>
public sealed class RoundPlannerTerminationTests
{
    private static IEnumerable<StyleRoundState> StyleStates()
    {
        foreach (var attempt in new[] { 1, 2 })
        foreach (var flags in Enumerable.Range(0, 64))
        foreach (var reverted in new[] { 0, 1, 2 })
        {
            yield return new StyleRoundState(attempt, (flags & 1) != 0, (flags & 2) != 0, (flags & 4) != 0, 2, reverted,
                reverted / 2d, (flags & 8) != 0, (flags & 16) != 0, (flags & 32) != 0);
        }
    }

    private static IEnumerable<RoundState> LoopStates(int iterations, int versions)
    {
        foreach (var last in Enum.GetValues<RoundDecision>())
        foreach (var rejections in new[] { 0, 1, 2 })
        foreach (var flags in Enumerable.Range(0, 32))
        foreach (var minutes in new[] { 1, 44 })
        {
            yield return new RoundState(iterations, versions, last, rejections, (flags & 1) != 0, (flags & 2) != 0, (flags & 4) != 0,
                (flags & 8) != 0, 1, 1_000, TimeSpan.FromMinutes(minutes), null, (flags & 16) != 0, 2_000);
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(4)]
    [InlineData(6)]
    public void The_loop_ends_after_at_most_max_versions_plus_three_iterations_even_if_the_state_lies(int maxVersions)
    {
        var review = new ReviewOptions { MaxVersions = maxVersions };

        var longest = Walk(review, versionsMayStall: true);

        Assert.InRange(longest, 1, maxVersions + RoundPlanner.EmergencyMargin);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    [InlineData(6)]
    public void With_truthful_counting_the_loop_ends_without_the_emergency_brake(int maxVersions)
    {
        var review = new ReviewOptions { MaxVersions = maxVersions };

        var longest = Walk(review, versionsMayStall: false);

        Assert.True(longest <= maxVersions + StyleOutcomeRule.MaxAttempts, $"The loop ran {longest} iterations.");
    }

    private static int Walk(ReviewOptions review, bool versionsMayStall)
    {
        var longest = 0;
        var open = new Stack<(int Iteration, int Versions, bool Style, int Attempt)>();
        var seen = new HashSet<(int, int, bool, int)>();
        open.Push((1, 1, false, 0));
        var styles = StyleStates().ToList();

        while (open.Count > 0)
        {
            var (iteration, versions, inStyle, attempt) = open.Pop();
            longest = Math.Max(longest, iteration);
            Assert.True(iteration <= 50, "The loop does not end.");

            var states = inStyle
                ? LoopStates(iteration, versions).Take(1).SelectMany(s => styles
                    .Where(y => versionsMayStall || y.Attempt == attempt)
                    .Select(y => s with { Style = y, StylePassEnabled = true }))
                : LoopStates(iteration, versions);

            foreach (var state in states)
            {
                var plan = RoundPlanner.Decide(state, review, StyleDefaults, DirectDefaults);
                var next = plan.Next switch
                {
                    NextStep.Revise or NextStep.Repair => (iteration + 1, versions + 1, false, 0),
                    NextStep.StylePass => (iteration + 1, versions, true, 1),
                    NextStep.StyleRetry => (iteration + 1, versions, true, 2),
                    _ => default,
                };
                if (next == default)
                    continue;
                if (seen.Add(next))
                    open.Push(next);
                if (versionsMayStall && !next.Item3)
                {
                    var stalled = (next.Item1, versions, false, 0);
                    if (seen.Add(stalled))
                        open.Push(stalled);
                }
            }
        }
        return longest;
    }
}
