using Geef.Atelier.Core.Configuration;
using Geef.Atelier.Core.Domain.Review;
using Geef.Atelier.Core.Domain.Review.Style;
using static Geef.Atelier.Tests.Review.Rules.ReviewRuleTestData;

namespace Geef.Atelier.Tests.Review.Rules;

/// <summary>The arithmetic of the run time: no run with the shipped options can reach the limit of the watchdog (60 minutes).</summary>
public sealed class RunTimeBudgetTests
{
    private static readonly TimeSpan HighestRunTimeLimit = TimeSpan.FromMinutes(55);

    private static readonly TimeSpan Watchdog = TimeSpan.FromMinutes(60);

    private static TimeSpan Minutes(double value) => TimeSpan.FromMinutes(value);

    [Fact]
    public void The_longest_run_stays_within_the_run_limit_and_below_the_watchdog()
    {
        var longest = RoundPlanner.LongestRun(ReviewDefaults, StyleDefaults, DirectDefaults);

        Assert.True(longest <= ReviewDefaults.RunTimeLimit, longest.ToString());
        Assert.True(ReviewDefaults.RunTimeLimit <= HighestRunTimeLimit);
        Assert.True(longest < Watchdog, longest.ToString());
        Assert.Equal(Minutes(55), longest);
    }

    [Fact]
    public void One_more_revision_takes_editor_writer_and_a_recheck_with_the_codex_calls_one_after_the_other() =>
        Assert.Equal(Minutes(4 + 10 + 6.5), RoundPlanner.RevisionAllowance(ReviewDefaults, DirectDefaults));

    [Theory]
    [InlineData(0, 8)]
    [InlineData(2_000, 8.4)]
    [InlineData(18_000, 11.6)]
    [InlineData(30_000, 14)]
    [InlineData(200_000, 14)]
    public void The_style_reserve_grows_with_the_text_up_to_the_style_limit(int chars, double minutes) =>
        Assert.Equal(Minutes(minutes), RoundPlanner.StyleReserve(chars, ReviewDefaults, StyleDefaults));

    [Theory]
    [InlineData(0, 240)]
    [InlineData(2_800, 273.6)]
    [InlineData(29_000, 588)]
    [InlineData(500_000, 600)]
    [InlineData(-1, 240)]
    [InlineData(int.MaxValue, 600)]
    public void The_limit_of_one_style_call_is_clamped(int chars, double seconds) =>
        Assert.Equal(TimeSpan.FromSeconds(seconds), StyleSplitter.CallLimit(chars, StyleDefaults));

    [Theory]
    [InlineData(0, 26.5)]
    [InlineData(40_000, 20.5)]
    public void A_revision_is_planned_only_while_it_still_fits(int chars, double latestMinute)
    {
        var state = new RoundState(1, 1, RoundDecision.First, 0, true, false, false, false, 5, 1_000, Minutes(latestMinute), null, true, chars);

        Assert.Equal(NextStep.Revise, RoundPlanner.Decide(state, ReviewDefaults, StyleDefaults, DirectDefaults).Next);
        Assert.Equal(ReviewStopReason.Budget, RoundPlanner.Decide(state with { Elapsed = Minutes(latestMinute) + TimeSpan.FromSeconds(1) },
            ReviewDefaults, StyleDefaults, DirectDefaults).Stop);
    }

    [Fact]
    public void No_simulated_run_with_the_longest_steps_passes_the_longest_run()
    {
        var random = new Random(55);
        var opening = ReviewDefaults.AdvisorTimeout + ReviewDefaults.AdvisorFallbackTimeout + ReviewDefaults.WriterTimeLimit + Minutes(6.5);
        var allowance = RoundPlanner.RevisionAllowance(ReviewDefaults, DirectDefaults);
        var longest = RoundPlanner.LongestRun(ReviewDefaults, StyleDefaults, DirectDefaults);

        for (var run = 0; run < 20_000; run++)
        {
            var share = run % 2 == 0 ? 1d : random.NextDouble();
            var chars = random.Next(0, 60_000);
            var elapsed = opening * share;
            var versions = 1;
            while (true)
            {
                var state = new RoundState(versions, versions, versions == 1 ? RoundDecision.First : RoundDecision.Accepted, 0, true,
                    false, false, false, 5, 1_000, elapsed, null, true, chars);
                if (RoundPlanner.Decide(state, ReviewDefaults, StyleDefaults, DirectDefaults).Next != NextStep.Revise)
                    break;
                elapsed += allowance * (run % 2 == 0 ? 1d : random.NextDouble());
                versions++;
            }

            var left = ReviewDefaults.RunTimeLimit - elapsed;
            var styleTime = TimeSpan.FromTicks(Math.Max(0, Math.Min(StyleDefaults.TotalTimeLimit.Ticks, left.Ticks)));
            Assert.True(elapsed + styleTime <= longest, $"Run {run} took {elapsed + styleTime}.");
        }
    }

    [Fact]
    public void Options_that_cannot_keep_the_limit_give_a_longer_run()
    {
        var slowWriter = new ReviewOptions { WriterTimeLimit = Minutes(45) };
        var lateLimit = new ReviewOptions { RunTimeLimit = Minutes(60) };

        Assert.True(RoundPlanner.LongestRun(slowWriter, StyleDefaults, DirectDefaults) > HighestRunTimeLimit);
        Assert.True(RoundPlanner.LongestRun(lateLimit, StyleDefaults, DirectDefaults) > HighestRunTimeLimit);
    }

    [Fact]
    public void A_run_limit_too_short_for_any_revision_counts_only_the_first_round_and_the_style_edit()
    {
        var review = new ReviewOptions { RunTimeLimit = Minutes(20) };

        Assert.Equal(Minutes(31.5), RoundPlanner.LongestRun(review, StyleDefaults, DirectDefaults));
    }
}
