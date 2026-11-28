namespace Geef.Atelier.Core.Domain.Review.Style;

/// <summary>Decides what becomes of a style round.</summary>
public static class StyleOutcomeRule
{
    /// <summary>Most attempts of the style edit in one run.</summary>
    public const int MaxAttempts = 2;

    /// <summary>Share of the words in reverted sections above which a second attempt is made.</summary>
    public const double MaxRevertedWordShare = 0.5;

    /// <summary>The decision about the style round <paramref name="state"/>.</summary>
    public static StyleDecision Decide(StyleRoundState state)
    {
        ArgumentNullException.ThrowIfNull(state);

        if (state.NoCredit)
            return NotApplied(StylePassReasons.Credit);

        var anotherAttempt = state.Attempt < MaxAttempts && state.TimeLeft;
        if (state.ServiceFailed)
        {
            if (anotherAttempt)
                return Retry;
            return NotApplied(state.TimeLeft ? StylePassReasons.Service : StylePassReasons.Time);
        }
        if (state.Unchanged)
            return new StyleDecision(StylePassState.AppliedNoChange, null, false);
        if (state.FidelityFailed)
            return NotApplied(StylePassReasons.Unverified);
        if ((state.WholeTextViolation || state.RevertedWordShare > MaxRevertedWordShare) && anotherAttempt)
            return Retry;
        if (state.WholeTextViolation || state.SectionsReverted >= state.Sections)
            return NotApplied(StylePassReasons.Rejected);
        return new StyleDecision(state.SectionsReverted == 0 ? StylePassState.Applied : StylePassState.PartlyApplied, null, false);
    }

    private static StyleDecision Retry { get; } = new(null, null, true);

    private static StyleDecision NotApplied(string reason) => new(StylePassState.NotApplied, reason, false);
}
