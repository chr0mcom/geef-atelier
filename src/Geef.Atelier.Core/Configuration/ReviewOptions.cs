namespace Geef.Atelier.Core.Configuration;

/// <summary>Whether new runs take the path with review rounds.</summary>
public enum ReviewMode { Off = 0, On = 1 }

/// <summary>Switches and limits of the path with review rounds (section <c>Review</c>).</summary>
public sealed class ReviewOptions
{
    /// <summary>Configuration section name.</summary>
    public const string SectionName = "Review";

    /// <summary>Model calls of <see cref="MaxModelCalls"/> that only the final style edit may use.</summary>
    public const int StyleCallReserve = 4;

    /// <summary>Path of new runs.</summary>
    public ReviewMode Mode { get; set; } = ReviewMode.Off;

    /// <summary>Mode per user name, overriding <see cref="Mode"/>.</summary>
    public Dictionary<string, ReviewMode> ModeOverrides { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Highest number of written versions of one run (first draft, revisions and repairs).</summary>
    public int MaxVersions { get; set; } = 4;

    /// <summary>Highest number of model calls of one run, fallbacks and third attempts included.</summary>
    public int MaxModelCalls { get; set; } = 28;

    /// <summary>Highest sum of prompt characters of all new roles in one run.</summary>
    public long MaxInputCharsPerRun { get; set; } = 2_000_000;

    /// <summary>Concurrent calls per provider name across the whole process; a provider that is not listed is not limited.</summary>
    public Dictionary<string, int> MaxConcurrentCalls { get; set; } = new(StringComparer.OrdinalIgnoreCase)
    {
        ["codex-cli"] = 1,
        ["claude-cli"] = 3,
        ["openrouter"] = 2,
    };

    /// <summary>Time limit of a whole run, from which revisions are planned.</summary>
    public TimeSpan RunTimeLimit { get; set; } = TimeSpan.FromMinutes(55);

    /// <summary>Time limit of all attempts of the first draft together.</summary>
    public TimeSpan WriterTimeLimit { get; set; } = TimeSpan.FromMinutes(20);

    /// <summary>Time limit of all attempts of one revision or repair together.</summary>
    public TimeSpan WriterRevisionTimeLimit { get; set; } = TimeSpan.FromMinutes(10);

    /// <summary>Time limit of the first attempt of the strategy advisor.</summary>
    public TimeSpan AdvisorTimeout { get; set; } = TimeSpan.FromMinutes(3);

    /// <summary>Time limit of the second attempt of the strategy advisor.</summary>
    public TimeSpan AdvisorFallbackTimeout { get; set; } = TimeSpan.FromMinutes(2);

    /// <summary>Time limit of the first attempt of every other new role.</summary>
    public TimeSpan RoleTimeout { get; set; } = TimeSpan.FromSeconds(150);

    /// <summary>Time limit of the second attempt of every other new role.</summary>
    public TimeSpan RoleFallbackTimeout { get; set; } = TimeSpan.FromSeconds(90);

    /// <summary>Reasoning effort of the strategy advisor.</summary>
    public string? AdvisorReasoningEffort { get; set; } = "medium";

    /// <summary>Reasoning effort of the iteration advisor (the editor between reviewers and writer).</summary>
    public string? EditorReasoningEffort { get; set; } = "medium";

    /// <summary>Reasoning effort of the model reviewers, the fidelity comparison included.</summary>
    public string? ReviewerReasoningEffort { get; set; } = "low";

    /// <summary>Characters of the files the strategy advisor gets at most; above it only the file map.</summary>
    public int AdvisorMaxFileChars { get; set; } = 60_000;

    /// <summary>Words of a text from which the requirements review also checks coverage of the material.</summary>
    public int CoverageFromWords { get; set; } = 1_200;

    /// <summary>Speaking speed as a range <c>low-high</c>, for a length given in minutes.</summary>
    public string WordsPerMinute { get; set; } = "110-150";

    /// <summary>Words on a page as a range <c>low-high</c>, for a length given in pages.</summary>
    public string WordsPerPage { get; set; } = "250-400";
}

/// <summary>Helpers on <see cref="ReviewOptions"/>.</summary>
public static class ReviewOptionsExtensions
{
    /// <summary>
    /// The mode for orders of <paramref name="user"/>: the entry of <see cref="ReviewOptions.ModeOverrides"/> for that user name,
    /// otherwise <see cref="ReviewOptions.Mode"/>.
    /// </summary>
    public static ReviewMode ModeFor(this ReviewOptions options, string? user)
    {
        ArgumentNullException.ThrowIfNull(options);
        return user is not null && options.ModeOverrides is { } overrides && overrides.TryGetValue(user, out var mode) ? mode : options.Mode;
    }
}
