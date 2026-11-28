using Geef.Atelier.Core.Configuration;
using Geef.Atelier.Core.Domain.Review;
using Geef.Atelier.Core.Domain.Review.Style;
using Geef.Atelier.Infrastructure.Pipeline;
using Geef.Atelier.Infrastructure.Pipeline.Direct.FactCheck;
using Geef.Atelier.Infrastructure.Pipeline.Review;
using Geef.Sdk.Context;
using Microsoft.Extensions.Logging.Abstractions;

namespace Geef.Atelier.Tests.Review.Pipeline;

/// <summary>
/// The end of a style round when something is missing or odd: an edit is never used unchecked, and nothing that was left out is
/// reported as applied.
/// </summary>
public sealed class StyleRoundSettlementTests
{
    private const string Original = "## A\n\nThe harbour museum is open every weekend morning.\n\n## B\n\nA ticket costs 12 euros at the desk.";
    private const string Edited = "## A\n\nThe harbour museum opens every weekend morning.\n\n## B\n\nA ticket costs 12 euros at the desk.";

    private static readonly StyleConstraints NoConstraints = new(null, 0, [], [], false, false, false, [], false, []);

    private static ReviewLedger StyleRound(string edited, int piecesNotEdited = 0, StyleCallOutcome outcome = StyleCallOutcome.Answered)
    {
        var ledger = new ReviewLedger(Guid.NewGuid(), new ReviewOptions(), new StylePassOptions(), TimeProvider.System);
        ledger.BeginRound(1, RoundKind.Draft, null);
        ledger.RecordVersion(1, Original, null);
        ledger.CloseCheckRound(1, null);
        ledger.BeginRound(2, RoundKind.StylePass, Original);
        ledger.RecordStyleAttempt(new StyleAttempt(2, 1, outcome, Original, [Original],
            outcome == StyleCallOutcome.Answered ? [edited] : [], outcome == StyleCallOutcome.Answered ? edited : null, piecesNotEdited,
            NoConstraints, [], null, "moonshotai/kimi-k3.1-pro", null, null, 1));
        return ledger;
    }

    private static StyleDecision Settle(ReviewLedger ledger)
    {
        var settlement = new StyleRoundSettlement(ledger, new FactCheckLedger(), new StylePassOptions(),
            NullLogger<StyleRoundSettlement>.Instance);
        settlement.Settle(new RunContext().Set(AtelierContextKeys.CurrentDraft, string.Empty), 2);
        return ledger.StyleRoundFor(2)!.Settlement!.Decision;
    }

    private static void Guard(ReviewLedger ledger, params StyleViolation[] violations) =>
        ledger.RecordStyleGuard(2, new StyleGuardResult(
            StyleSplitter.Sections(ledger.StyleRoundFor(2)!.Attempt.OriginalPieces, ledger.StyleRoundFor(2)!.Attempt.EditedPieces),
            violations));

    private static void Compared(ReviewLedger ledger, bool failed = false) =>
        ledger.RecordFidelity(2, new FidelityResult(failed, [], [], 0, "m"));

    [Fact]
    public void An_edit_without_the_checks_of_its_sections_is_not_used()
    {
        var ledger = StyleRound(Edited);
        Compared(ledger);

        var decision = Settle(ledger);

        Assert.Equal((StylePassState.NotApplied, StylePassReasons.Unverified), (decision.Final!.Value, decision.Reason));
        Assert.Equal((Original, 1), (ledger.Delivered!.Text, ledger.Delivered.Iteration));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void An_edit_without_a_comparison_of_every_changed_section_is_not_used(bool failed)
    {
        var ledger = StyleRound(Edited);
        Guard(ledger);
        if (failed)
            Compared(ledger, failed: true);

        var decision = Settle(ledger);

        Assert.Equal((StylePassState.NotApplied, StylePassReasons.Unverified), (decision.Final!.Value, decision.Reason));
        Assert.Equal(Original, ledger.Delivered!.Text);
    }

    [Fact]
    public void An_edit_checked_and_compared_is_applied_and_delivered_from_its_iteration()
    {
        var ledger = StyleRound(Edited);
        Guard(ledger);
        Compared(ledger);

        Assert.Equal(StylePassState.Applied, Settle(ledger).Final);
        Assert.Equal((Edited, 2, IterationDecisionCodes.StyleApplied),
            (ledger.Delivered!.Text, ledger.Delivered.Iteration, ledger.RoundFor(2)!.DecisionCode));
    }

    [Fact]
    public void An_edit_of_which_nothing_is_left_after_the_fall_back_is_not_reported_as_partly_applied()
    {
        var ledger = StyleRound(Edited);
        Guard(ledger, new StyleViolation(StyleViolationCategories.Changed, "open", "opens", 0));
        Compared(ledger);

        var decision = Settle(ledger);

        Assert.Equal((StylePassState.NotApplied, StylePassReasons.Rejected), (decision.Final!.Value, decision.Reason));
        Assert.Equal((Original, 1, IterationDecisionCodes.StyleNotUsed),
            (ledger.Delivered!.Text, ledger.Delivered.Iteration, ledger.RoundFor(2)!.DecisionCode));
    }

    [Fact]
    public void An_edit_with_pieces_that_were_never_edited_is_only_partly_applied()
    {
        var ledger = StyleRound(Edited, piecesNotEdited: 1);
        Guard(ledger);
        Compared(ledger);

        Assert.Equal(StylePassState.PartlyApplied, Settle(ledger).Final);
    }

    [Theory]
    [InlineData(nameof(StyleCallOutcome.NoCredit), StylePassReasons.Credit, false)]
    [InlineData(nameof(StyleCallOutcome.OutOfTime), StylePassReasons.Time, false)]
    [InlineData(nameof(StyleCallOutcome.ServiceFailed), null, true)]
    public void A_round_without_an_answer_ends_or_asks_for_a_second_attempt(string how, string? reason, bool retry)
    {
        var outcome = Enum.Parse<StyleCallOutcome>(how);
        var decision = Settle(StyleRound(Edited, outcome: outcome));

        Assert.Equal((reason, retry), (decision.Reason, decision.Retry));
    }

    [Fact]
    public void A_settlement_that_cannot_be_made_ends_with_the_checked_version()
    {
        var ledger = StyleRound(Edited);

        new StyleRoundSettlement(ledger, new FactCheckLedger(), new StylePassOptions(), NullLogger<StyleRoundSettlement>.Instance)
            .Abandon(2);

        Assert.Equal((Original, StylePassState.NotApplied, StylePassReasons.Unverified),
            (ledger.Delivered!.Text, ledger.Delivered.StyleState, ledger.Delivered.StyleReason));
    }
}
