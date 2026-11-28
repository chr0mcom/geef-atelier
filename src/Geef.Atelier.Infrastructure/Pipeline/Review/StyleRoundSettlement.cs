using Geef.Atelier.Core.Configuration;
using Geef.Atelier.Core.Domain.Checks;
using Geef.Atelier.Core.Domain.Crew.Models;
using Geef.Atelier.Core.Domain.FactCheck;
using Geef.Atelier.Core.Domain.Review;
using Geef.Atelier.Core.Domain.Review.Style;
using Geef.Atelier.Core.Domain.Warnings;
using Geef.Atelier.Infrastructure.Pipeline.Direct.FactCheck;
using Geef.Sdk.Context;
using Microsoft.Extensions.Logging;

namespace Geef.Atelier.Infrastructure.Pipeline.Review;

/// <summary>
/// The end of a style round (<c>StyleOutcomeRule</c> in the same evaluation step): sections with a violation fall back to the checked
/// text, the assembled text is checked as a whole, and the round either asks for a second attempt or decides what is delivered. An
/// edit is never used unchecked: without the checks of the sections, or without a comparison of every changed section that passed
/// them, it counts as unverified. An edit of which nothing is left is not applied, and one with pieces that were never edited is only
/// partly applied. For a used edit the fact check protocol gets the round of the checked version carried over to the delivered text.
/// </summary>
internal sealed class StyleRoundSettlement(
    ReviewLedger ledger,
    FactCheckLedger factChecks,
    ReviewOptions review,
    StylePassOptions style,
    ILogger<StyleRoundSettlement> logger)
{
    /// <summary>Settles the style round of <paramref name="iteration"/>.</summary>
    public void Settle(IRunContext context, int iteration)
    {
        var round = ledger.StyleRoundFor(iteration) ?? throw new InvalidOperationException($"Iteration {iteration} has no style attempt.");
        var checkedVersion = ledger.Champion ?? throw new InvalidOperationException("The style edit needs a checked version.");
        var attempt = round.Attempt;
        var champion = ledger.ChampionText;
        var constraints = context.TryGet(AtelierContextKeys.OrderConstraints, out var c) && c is not null ? c : OrderConstraints.None;
        var revision = (context.TryGet(AtelierContextKeys.RevisionHint, out var hint) && !string.IsNullOrWhiteSpace(hint))
            || ledger.Predecessor is { RestyleOnly: true, Revision: true };

        var answered = attempt is { Outcome: StyleCallOutcome.Answered, Edited: not null };
        var unchanged = answered && SameWording(attempt.Edited!, attempt.Original);
        IReadOnlyList<StyleSection> sections = !answered ? []
            : round.Guard?.Sections ?? StyleSplitter.Sections(attempt.OriginalPieces, attempt.EditedPieces);
        var rejectedByGuard = (round.Guard?.Violations ?? []).Select(v => v.Section).ToHashSet();
        var toCompare = sections.Any(s => !rejectedByGuard.Contains(s.Index) && !SameWording(s.Original, s.Edited));
        var unverified = answered && !unchanged && (round.Guard is null || (toCompare && round.Fidelity is not { Failed: false }));

        var violations = (round.Guard?.Violations ?? []).Concat(round.Fidelity?.Violations ?? []).ToList();
        var reverted = violations.Where(v => v.Section >= 0).Select(v => v.Section).Where(i => sections.Any(s => s.Index == i)).ToHashSet();
        var assembled = answered ? StyleGuard.Assemble(sections, reverted) : champion;
        if (SameWording(assembled, champion))
            assembled = champion;

        var whole = violations.Where(v => v.Section == StyleViolation.WholeText).ToList();
        if (answered && !ReferenceEquals(assembled, champion))
            whole.AddRange(StyleGuard.CheckWhole(champion, assembled, constraints, revision, ledger.Rubric?.Length));

        var words = sections.Sum(s => (long)DraftCheckEvaluator.CountWords(s.Original));
        var revertedWords = sections.Where(s => reverted.Contains(s.Index)).Sum(s => (long)DraftCheckEvaluator.CountWords(s.Original));
        var state = new StyleRoundState(attempt.Number, attempt.Outcome is StyleCallOutcome.ServiceFailed or StyleCallOutcome.OutOfTime
                || attempt is { Outcome: StyleCallOutcome.Answered, Edited: null },
            unchanged, unverified, sections.Count, reverted.Count, words == 0 ? 0 : (double)revertedWords / words, whole.Count > 0,
            attempt.Outcome != StyleCallOutcome.OutOfTime && SecondAttemptFits(attempt), attempt.Outcome == StyleCallOutcome.NoCredit);

        var decision = StyleOutcomeRule.Decide(state);
        if (decision.Final is StylePassState.Applied or StylePassState.PartlyApplied && ReferenceEquals(assembled, champion))
            decision = new StyleDecision(StylePassState.NotApplied, StylePassReasons.Rejected, false);
        else if (decision.Final == StylePassState.Applied && attempt.PiecesNotEdited > 0)
            decision = decision with { Final = StylePassState.PartlyApplied };

        ledger.RecordStyleSettlement(iteration, new StyleSettlement(state, decision, assembled, reverted, whole));
        ledger.CloseStyleRound(iteration, decision.Final switch
        {
            StylePassState.Applied => IterationDecisionCodes.StyleApplied,
            StylePassState.PartlyApplied => IterationDecisionCodes.StylePartly,
            StylePassState.AppliedNoChange => IterationDecisionCodes.StyleNoChange,
            _ => IterationDecisionCodes.StyleNotUsed,
        });
        logger.LogInformation(
            "Run {RunId}: style round {Iteration} (attempt {Attempt}): {Result}, reason {Reason}, {Reverted} of {Sections} sections reverted, violations {Violations}.",
            ledger.RunId, iteration, attempt.Number, decision.Retry ? "retry" : decision.Final.ToString(), decision.Reason,
            reverted.Count, sections.Count, string.Join(",", violations.Concat(whole).Select(v => v.Category).Distinct()));

        if (decision.Final is not { } final)
            return;
        var used = final is StylePassState.Applied or StylePassState.PartlyApplied;
        ledger.SetDelivered(new DeliveredText(used ? assembled : champion, used ? iteration : checkedVersion.Iteration, final, decision.Reason));
        if (used)
            CarryFacts(iteration, checkedVersion.Iteration, assembled);
    }

    /// <summary>
    /// Ends the style round of <paramref name="iteration"/> without using it, after <see cref="Settle"/> failed: the checked version
    /// is delivered. Never throws.
    /// </summary>
    public void Abandon(int iteration)
    {
        try
        {
            if (ledger.Champion is not { } checkedVersion)
                return;
            if (ledger.StyleRoundFor(iteration) is { } round && round.Settlement is null)
            {
                var state = new StyleRoundState(round.Attempt.Number, false, false, true, 0, 0, 0, false, false);
                ledger.RecordStyleSettlement(iteration, new StyleSettlement(state,
                    new StyleDecision(StylePassState.NotApplied, StylePassReasons.Unverified, false), ledger.ChampionText,
                    new HashSet<int>(), []));
            }
            ledger.CloseStyleRound(iteration, IterationDecisionCodes.StyleNotUsed);
            ledger.SetDelivered(new DeliveredText(ledger.ChampionText, checkedVersion.Iteration, StylePassState.NotApplied,
                StylePassReasons.Unverified));
        }
        catch (Exception ex)
        {
            logger.LogError("Run {RunId}: style round {Iteration} could not be abandoned: {Error}", ledger.RunId, iteration, ex.ToRedactedLogText());
        }
    }

    private bool SecondAttemptFits(StyleAttempt attempt)
    {
        if (attempt.Number >= StyleOutcomeRule.MaxAttempts)
            return false;
        var largest = attempt.OriginalPieces.Select(p => p.Length).DefaultIfEmpty(attempt.Original.Length).Max();
        return ledger.TimeLeft(ModelSlot.StyleEditor) >= StyleSplitter.CallLimit(largest, style)
            && ledger.ModelCalls + attempt.OriginalPieces.Count + 1 <= review.MaxModelCalls;
    }

    private void CarryFacts(int iteration, int checkedIteration, string delivered)
    {
        if (factChecks.For(checkedIteration) is not { } checkedRound)
            return;
        var answered = factChecks.AnsweredBefore(iteration);
        var open = checkedRound.Status == FactRoundStatus.Checked
            ? FactCarryOver.Merge([], answered.OrderByDescending(r => r.Iteration).Select(r => r.Open), delivered)
            : [];
        var notShown = answered.Select(r => r.NotShown).Append(checkedRound.NotShown).Max();
        factChecks.Record(new FactCheckRound(iteration, checkedRound.Mode, checkedRound.Scope, checkedRound.Status, open, 0,
            checkedRound.Model, false, FactCheckRound.HashOf(delivered), notShown));
    }

    private static bool SameWording(string left, string right) =>
        string.Equals(left.ReplaceLineEndings("\n").Trim(), right.ReplaceLineEndings("\n").Trim(), StringComparison.Ordinal);
}
