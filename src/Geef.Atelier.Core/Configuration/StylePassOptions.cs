namespace Geef.Atelier.Core.Configuration;

/// <summary>Whether a run with review rounds ends with the style edit.</summary>
public enum StylePassMode { Off = 0, On = 1 }

/// <summary>Switches and limits of the final style edit (section <c>StylePass</c>).</summary>
public sealed class StylePassOptions
{
    /// <summary>Configuration section name.</summary>
    public const string SectionName = "StylePass";

    /// <summary>Providers used when <see cref="Providers"/> is empty.</summary>
    public static IReadOnlyList<string> DefaultProviders { get; } = ["deepinfra", "fireworks", "together", "digitalocean", "morph", "reka"];

    /// <summary>Whether the style edit runs.</summary>
    public StylePassMode Mode { get; set; } = StylePassMode.On;

    /// <summary>Reasoning effort of the style edit; empty or <c>max</c> is rejected at start.</summary>
    public string ReasoningEffort { get; set; } = "high";

    /// <summary>
    /// Upstream providers the request is limited to. Empty means <see cref="DefaultProviders"/>
    /// (<see cref="StylePassOptionsExtensions.EffectiveProviders"/>); the list starts empty because configuration binding appends to
    /// a list that already has entries.
    /// </summary>
    public List<string> Providers { get; set; } = [];

    /// <summary>Texts above this many characters are split into several calls.</summary>
    public int SplitAboveChars { get; set; } = 40_000;

    /// <summary>Fixed part of the time limit of one call, and its lower bound.</summary>
    public TimeSpan BaseTimeout { get; set; } = TimeSpan.FromMinutes(4);

    /// <summary>Part of the time limit of one call per 1,000 characters.</summary>
    public TimeSpan TimeoutPer1000Chars { get; set; } = TimeSpan.FromSeconds(12);

    /// <summary>Upper bound of the time limit of one call.</summary>
    public TimeSpan MaxTimeout { get; set; } = TimeSpan.FromMinutes(10);

    /// <summary>Time limit of all style calls, attempts and the fidelity comparison together.</summary>
    public TimeSpan TotalTimeLimit { get; set; } = TimeSpan.FromMinutes(14);

    /// <summary>Output limit: this plus one token per character of the text.</summary>
    public int MaxTokensBase { get; set; } = 20_000;

    /// <summary>Lower bound of the output limit.</summary>
    public int MaxTokensFloor { get; set; } = 24_000;

    /// <summary>Upper bound of the output limit.</summary>
    public int MaxTokensCeiling { get; set; } = 64_000;

    /// <summary>Share of the words below which a shortening is disclosed in the report.</summary>
    public double MinKeptShare { get; set; } = 0.5;

    /// <summary>Share of the words below which a shortening is a violation.</summary>
    public double HardMinKeptShare { get; set; } = 0.25;

    /// <summary>Allowed growth of a section in percent of its characters.</summary>
    public int GrowthAllowancePercent { get; set; } = 5;

    /// <summary>Allowed growth of a section in characters; the larger of both allowances counts.</summary>
    public int GrowthAllowanceChars { get; set; } = 100;

    /// <summary>Words from which a passage in double quotes counts as a quotation.</summary>
    public int QuotationMinWords { get; set; } = 5;

    /// <summary>Losses of the category <c>other</c> that are only disclosed; more of them are a violation.</summary>
    public int MaxDisclosedLosses { get; set; } = 2;

    /// <summary>Whether a text that was already edited in the earlier version gets the note about it.</summary>
    public bool AlreadyEditedNote { get; set; } = true;
}

/// <summary>Helpers on <see cref="StylePassOptions"/>.</summary>
public static class StylePassOptionsExtensions
{
    /// <summary><see cref="StylePassOptions.Providers"/>, or <see cref="StylePassOptions.DefaultProviders"/> when it is empty.</summary>
    public static IReadOnlyList<string> EffectiveProviders(this StylePassOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return options.Providers is { Count: > 0 } configured ? configured : StylePassOptions.DefaultProviders;
    }
}
