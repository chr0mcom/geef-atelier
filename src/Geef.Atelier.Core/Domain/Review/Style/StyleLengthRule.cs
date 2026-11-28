using Geef.Atelier.Core.Domain.Checks;

namespace Geef.Atelier.Core.Domain.Review.Style;

/// <summary>
/// The length a final style edit has to keep, stricter than the check of a draft: a limit stated as a range, a minimum, a maximum or a
/// word band worked out from minutes or pages holds word for word, without the tolerance of
/// <see cref="DraftCheckEvaluator.AcceptedBounds"/>. An approximate or plain length (<see cref="LengthKind.About"/>,
/// <see cref="LengthKind.Stated"/>, or one single figure) keeps its tolerance.
/// </summary>
public static class StyleLengthRule
{
    /// <summary>The limits as stated, <c>null</c> for an open side, or <c>null</c> altogether for a length that keeps its tolerance.</summary>
    public static (int? Low, int? High)? Stated(LengthConstraint length)
    {
        ArgumentNullException.ThrowIfNull(length);
        if (length.Kind is LengthKind.About or LengthKind.Stated || length.Min is { } min && min == length.Max)
            return null;
        return (length.Kind == LengthKind.AtMost ? null : length.Min, length.Kind == LengthKind.AtLeast ? null : length.Max);
    }

    /// <summary>
    /// The limits the edited text has to keep when the checked text has <paramref name="checkedCount"/> words or characters: each stated
    /// limit the checked text keeps word for word, and for a limit it misses within the tolerance its own count, so that the edit never
    /// moves further away. <c>null</c> when only the check with tolerance applies: for a length that keeps its tolerance, and when the
    /// checked text is already outside it.
    /// </summary>
    public static (int? Low, int? High)? Bounds(LengthConstraint length, int checkedCount)
    {
        if (Stated(length) is not { } stated)
            return null;
        var (acceptedLow, acceptedHigh) = DraftCheckEvaluator.AcceptedBounds(length);
        if (checkedCount < acceptedLow || checkedCount > acceptedHigh)
            return null;
        return (stated.Low is { } low ? Math.Min(low, checkedCount) : null, stated.High is { } high ? Math.Max(high, checkedCount) : null);
    }

    /// <summary>The words or characters of <paramref name="text"/> in the unit of <paramref name="length"/>, counted as the checks count.</summary>
    public static int Count(string text, LengthConstraint length)
    {
        ArgumentNullException.ThrowIfNull(length);
        return length.Unit == LengthUnit.Words ? DraftCheckEvaluator.CountWords(text) : DraftCheckEvaluator.CountCharacters(text);
    }
}
