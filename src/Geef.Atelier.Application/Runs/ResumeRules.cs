using Geef.Atelier.Application.Orders;
using Geef.Atelier.Core.Domain;
using Geef.Atelier.Core.Domain.Reports;
using Geef.Atelier.Core.Domain.Review;
using Geef.Atelier.Core.Domain.Review.Style;

namespace Geef.Atelier.Application.Runs;

/// <summary>When "Resume" is refused, the same on the run page and in the service.</summary>
public static class ResumeRules
{
    /// <summary>True for a run of an order that changes an earlier version (<see cref="RunEntity.RevisionHint"/> not blank).</summary>
    public static bool ChangesAnEarlierVersion(this RunEntity run) =>
        run is { OrderId: not null } && !string.IsNullOrWhiteSpace(run.RevisionHint);

    /// <summary>
    /// The sentence that refuses "Resume" for <paramref name="run"/> without looking at the other versions of its order:
    /// <see cref="RevisionLines.ResumeChangedText"/> when the run changed an earlier version and already has its own text (resuming it would
    /// make the same change again to a text that has it); <c>null</c> otherwise.
    /// </summary>
    public static string? ResumeRefusal(this RunEntity run) =>
        run.ChangesAnEarlierVersion() && !string.IsNullOrWhiteSpace(run.FinalText) ? RevisionLines.ResumeChangedText : null;

    /// <summary>
    /// The text a resumed run starts from: the delivered text; without one, the version of the latest iteration the review rounds
    /// adopted (<see cref="IterationDecisionCodes.First"/> or <see cref="IterationDecisionCodes.Accepted"/>), so that a version that
    /// was not adopted is never taken over; without such a decision, the text of the latest iteration. <c>null</c> when the run has
    /// no text at all.
    /// </summary>
    public static string? SeedText(this RunDetails details)
    {
        if (!string.IsNullOrWhiteSpace(details.Run.FinalText))
            return details.Run.FinalText;

        var latestFirst = details.Iterations.Select(i => i.Iteration).OrderByDescending(i => i.IterationNumber).ToList();
        var adopted = latestFirst.FirstOrDefault(i => i.Decision is IterationDecisionCodes.First or IterationDecisionCodes.Accepted);
        return (adopted ?? latestFirst.FirstOrDefault())?.ArtifactText;
    }

    /// <summary>
    /// True when <paramref name="run"/> only has to catch up the final style edit of <paramref name="parent"/>, so that its text is not
    /// checked again: it asks for no change, it starts from exactly the delivered text of <paramref name="parent"/>, and the report of
    /// <paramref name="parent"/> has review rounds whose style edit was not applied for another reason than being switched off.
    /// Without a readable report the run goes through all rounds.
    /// </summary>
    public static bool CatchesUpStyleEditOnly(this RunEntity run, RunEntity parent) =>
        string.IsNullOrWhiteSpace(run.RevisionHint)
        && run.ParentRunId == parent.Id
        && !string.IsNullOrWhiteSpace(parent.FinalText)
        && string.Equals(run.SeedDraftText, parent.FinalText, StringComparison.Ordinal)
        && RunReportJson.TryParse(parent.ReportJson)?.Review?.Style is { State: StylePassState.NotApplied } style
        && !string.Equals(style.Reason, StylePassReasons.SwitchedOff, StringComparison.Ordinal);
}
