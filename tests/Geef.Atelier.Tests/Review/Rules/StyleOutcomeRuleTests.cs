using Geef.Atelier.Core.Domain.Review;
using Geef.Atelier.Core.Domain.Review.Style;

namespace Geef.Atelier.Tests.Review.Rules;

public sealed class StyleOutcomeRuleTests
{
    private static readonly StyleRoundState Clean = new(1, false, false, false, 4, 0, 0, false, true);

    [Fact]
    public void A_clean_edit_is_applied() =>
        Assert.Equal(new StyleDecision(StylePassState.Applied, null, false), StyleOutcomeRule.Decide(Clean));

    [Fact]
    public void No_credit_ends_at_once() =>
        Assert.Equal(new StyleDecision(StylePassState.NotApplied, StylePassReasons.Credit, false),
            StyleOutcomeRule.Decide(Clean with { NoCredit = true, ServiceFailed = true }));

    [Fact]
    public void A_failed_service_gets_one_more_attempt_when_time_allows()
    {
        var failed = Clean with { ServiceFailed = true };

        Assert.True(StyleOutcomeRule.Decide(failed).Retry);
        Assert.Equal(StylePassReasons.Time, StyleOutcomeRule.Decide(failed with { TimeLeft = false }).Reason);
        Assert.Equal(StylePassReasons.Service, StyleOutcomeRule.Decide(failed with { Attempt = 2 }).Reason);
    }

    [Fact]
    public void An_unchanged_answer_is_its_own_state() =>
        Assert.Equal(StylePassState.AppliedNoChange, StyleOutcomeRule.Decide(Clean with { Unchanged = true }).Final);

    [Fact]
    public void Without_the_comparison_the_edit_is_not_used() =>
        Assert.Equal(StylePassReasons.Unverified, StyleOutcomeRule.Decide(Clean with { FidelityFailed = true }).Reason);

    [Fact]
    public void A_violation_of_the_whole_text_retries_and_then_rejects()
    {
        var broken = Clean with { WholeTextViolation = true };

        Assert.True(StyleOutcomeRule.Decide(broken).Retry);
        Assert.Equal(StylePassReasons.Rejected, StyleOutcomeRule.Decide(broken with { Attempt = 2 }).Reason);
        Assert.Equal(StylePassReasons.Rejected, StyleOutcomeRule.Decide(broken with { TimeLeft = false }).Reason);
    }

    [Fact]
    public void More_than_half_reverted_retries_and_then_keeps_the_rest()
    {
        var mostly = Clean with { SectionsReverted = 3, RevertedWordShare = 0.7 };

        Assert.True(StyleOutcomeRule.Decide(mostly).Retry);
        Assert.Equal(StylePassState.PartlyApplied, StyleOutcomeRule.Decide(mostly with { Attempt = 2 }).Final);
    }

    [Theory]
    [InlineData(1, 0.2, StylePassState.PartlyApplied)]
    [InlineData(2, 0.5, StylePassState.PartlyApplied)]
    [InlineData(4, 0.4, StylePassState.NotApplied)]
    public void Reverted_sections_make_it_partly_applied_and_all_of_them_not_applied(int reverted, double share, StylePassState expected) =>
        Assert.Equal(expected, StyleOutcomeRule.Decide(Clean with { SectionsReverted = reverted, RevertedWordShare = share }).Final);
}
