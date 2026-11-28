using System.Globalization;

namespace Geef.Atelier.Application.Orders;

/// <summary>
/// Every sentence that says how long writing takes, in one place, so that the figures can be set from measurements. The figures for
/// the path with review rounds are provisional. The sentences of the direct path stand beside them for orders without review rounds.
/// </summary>
public static class OrderTimeLines
{
    /// <summary>Usual lower end for a short text with review rounds, in minutes (provisional).</summary>
    public const int ShortTextFromMinutes = 5;

    /// <summary>Usual upper end for a short text with review rounds, in minutes (provisional).</summary>
    public const int ShortTextToMinutes = 15;

    /// <summary>Longest usual time for a long text with review rounds, in minutes (provisional).</summary>
    public const int LongTextUpToMinutes = 45;

    /// <summary>Under the progress steps of an order without review rounds.</summary>
    public const string DirectProgress = "Usually about 5 minutes.";

    /// <summary>On the pages that explain Atelier, for the way without review rounds.</summary>
    public const string DirectExplained = "This takes from less than a minute to several minutes.";

    /// <summary>How long a text with review rounds usually takes.</summary>
    public static string ReviewedUsual { get; } = string.Format(CultureInfo.InvariantCulture,
        "Usually {0} to {1} minutes for a short text, and up to {2} minutes for a long one.",
        ShortTextFromMinutes, ShortTextToMinutes, LongTextUpToMinutes);

    /// <summary>The sentence under the progress steps.</summary>
    public static string Progress(bool reviewed) => reviewed ? ReviewedUsual : DirectProgress;

    /// <summary>The sentence on the pages that explain Atelier.</summary>
    public static string Explained(bool reviewed) => reviewed ? ReviewedUsual : DirectExplained;
}
