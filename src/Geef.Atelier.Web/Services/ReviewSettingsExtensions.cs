using Geef.Atelier.Core.Configuration;
using Geef.Atelier.Core.Domain.Review;
using Microsoft.Extensions.Options;

namespace Geef.Atelier.Web.Services;

/// <summary>Binds the settings of the review rounds and of the final style edit and rejects unusable values at start.</summary>
internal static class ReviewSettingsExtensions
{
    /// <summary>Lowest value of <see cref="ReviewOptions.MaxModelCalls"/>.</summary>
    public const int MinModelCalls = 8;

    /// <summary>Longest duration a run may be able to reach; it stays below the limit of the run watchdog.</summary>
    public static readonly TimeSpan LongestRunLimit = TimeSpan.FromMinutes(55);

    /// <summary>Registers <see cref="ReviewOptions"/> and <see cref="StylePassOptions"/>, both validated when the host starts.</summary>
    public static IServiceCollection AddReviewSettings(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<StylePassOptions>()
            .Bind(configuration.GetSection(StylePassOptions.SectionName))
            .Validate(
                o => IsUsableEffort(o.ReasoningEffort),
                $"{StylePassOptions.SectionName}:{nameof(StylePassOptions.ReasoningEffort)} must not be empty or \"max\".")
            .ValidateOnStart();

        services.AddOptions<ReviewOptions>()
            .Bind(configuration.GetSection(ReviewOptions.SectionName))
            .Validate(
                o => o.MaxVersions >= 1,
                $"{ReviewOptions.SectionName}:{nameof(ReviewOptions.MaxVersions)} must be at least 1.")
            .Validate(
                o => o.MaxModelCalls >= MinModelCalls,
                $"{ReviewOptions.SectionName}:{nameof(ReviewOptions.MaxModelCalls)} must be at least {MinModelCalls}.")
            .Validate<IOptions<StylePassOptions>, IOptions<DirectOptions>>(
                (review, style, direct) => !IsSwitchedOnForSomeone(review)
                    || RoundPlanner.LongestRun(review, style.Value, direct.Value) <= LongestRunLimit,
                $"The time limits of the sections {ReviewOptions.SectionName}, {StylePassOptions.SectionName} and {DirectOptions.SectionName} allow runs longer than {LongestRunLimit.TotalMinutes:0} minutes.")
            .ValidateOnStart();

        return services;
    }

    private static bool IsUsableEffort(string? effort) =>
        !string.IsNullOrWhiteSpace(effort) && !string.Equals(effort.Trim(), "max", StringComparison.OrdinalIgnoreCase);

    private static bool IsSwitchedOnForSomeone(ReviewOptions options) =>
        options.Mode == ReviewMode.On || options.ModeOverrides.Values.Contains(ReviewMode.On);
}
