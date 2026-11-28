using System.Globalization;

namespace Geef.Atelier.Application.Orders;

/// <summary>
/// Every sentence that says how long writing takes, in one place, for the web pages and for AI assistants. The figures for the path
/// with review rounds come from measurements with short and medium texts; the upper end for long texts follows from the shipped time
/// limit of a task (<c>Review:RunTimeLimit</c>, 55 minutes) with the time before writing starts on top. The sentences of the direct
/// path stand beside them for orders without review rounds.
/// </summary>
public static class OrderTimeLines
{
    /// <summary>Usual lower end for a short text with review rounds, in minutes.</summary>
    public const int ShortTextFromMinutes = 2;

    /// <summary>Usual upper end for a short text with review rounds, in minutes.</summary>
    public const int ShortTextToMinutes = 10;

    /// <summary>Longest time a long text with files can take with the shipped limits, in minutes ("about an hour").</summary>
    public const int LongTextUpToMinutes = 60;

    /// <summary>How long an AI assistant keeps checking before it leaves the rest to the person, in minutes.</summary>
    public const int AssistantKeepsCheckingMinutes = 45;

    /// <summary>Under the progress steps of an order without review rounds.</summary>
    public const string DirectProgress = "Usually about 5 minutes.";

    /// <summary>On the pages that explain Atelier, for the way without review rounds.</summary>
    public const string DirectExplained = "This takes from less than a minute to several minutes.";

    /// <summary>For AI assistants, in tool descriptions and answers.</summary>
    public const string AssistantUsual =
        "Short texts usually take 2 to 10 minutes, long ones with files up to about an hour.";

    /// <summary>For AI assistants: how long to keep checking and what to tell the person.</summary>
    public const string AssistantComeBack =
        "Check for up to 45 minutes; after the first check, say their text will be waiting in My work.";

    /// <summary>How long a text with review rounds usually takes.</summary>
    public static string ReviewedUsual { get; } = string.Format(CultureInfo.InvariantCulture,
        "Usually {0} to {1} minutes for a short text. A long text with files can take up to about an hour.",
        ShortTextFromMinutes, ShortTextToMinutes);

    /// <summary>The sentence under the progress steps.</summary>
    public static string Progress(bool reviewed) => reviewed ? ReviewedUsual : DirectProgress;

    /// <summary>The sentence on the pages that explain Atelier.</summary>
    public static string Explained(bool reviewed) => reviewed ? ReviewedUsual : DirectExplained;
}
