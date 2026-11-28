using Geef.Atelier.Core.Configuration;
using Geef.Atelier.Core.Domain.Crew.Models;
using Geef.Atelier.Infrastructure.Pricing;
using Geef.Atelier.Web.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Geef.Atelier.Tests.Application;

/// <summary>
/// The settings of the review rounds: what ships in <c>src/Geef.Atelier.Web/appsettings.json</c> and which values stop the host at start.
/// The review rounds ship switched on, in the code and in the settings.
/// </summary>
public sealed class ReviewSettingsTests
{
    [Fact]
    public void The_review_rounds_ship_switched_on_with_the_limits_of_the_code()
    {
        using var provider = Provider(Shipped().Build());
        provider.GetRequiredService<IStartupValidator>().Validate();

        var review = provider.GetRequiredService<IOptions<ReviewOptions>>().Value;
        var defaults = new ReviewOptions();

        Assert.Equal(ReviewMode.On, review.Mode);
        Assert.Equal(ReviewMode.On, defaults.Mode);
        Assert.Empty(review.ModeOverrides);
        Assert.Equal(
            (defaults.MaxVersions, defaults.MaxModelCalls, defaults.MaxInputCharsPerRun, defaults.AdvisorMaxFileChars, defaults.CoverageFromWords),
            (review.MaxVersions, review.MaxModelCalls, review.MaxInputCharsPerRun, review.AdvisorMaxFileChars, review.CoverageFromWords));
        Assert.Equal(
            (defaults.RunTimeLimit, defaults.WriterTimeLimit, defaults.WriterRevisionTimeLimit, defaults.AdvisorTimeout),
            (review.RunTimeLimit, review.WriterTimeLimit, review.WriterRevisionTimeLimit, review.AdvisorTimeout));
        Assert.Equal(
            (defaults.AdvisorFallbackTimeout, defaults.RoleTimeout, defaults.RoleFallbackTimeout),
            (review.AdvisorFallbackTimeout, review.RoleTimeout, review.RoleFallbackTimeout));
        Assert.Equal(
            (defaults.AdvisorReasoningEffort, defaults.EditorReasoningEffort, defaults.ReviewerReasoningEffort, defaults.WordsPerMinute, defaults.WordsPerPage),
            (review.AdvisorReasoningEffort, review.EditorReasoningEffort, review.ReviewerReasoningEffort, review.WordsPerMinute, review.WordsPerPage));
        Assert.Equal(defaults.MaxConcurrentCalls.OrderBy(p => p.Key), review.MaxConcurrentCalls.OrderBy(p => p.Key));
    }

    [Fact]
    public void The_style_edit_ships_with_the_providers_and_limits_of_the_code()
    {
        using var provider = Provider(Shipped().Build());

        var style = provider.GetRequiredService<IOptions<StylePassOptions>>().Value;
        var defaults = new StylePassOptions();

        Assert.Equal(StylePassMode.On, style.Mode);
        Assert.Equal("high", style.ReasoningEffort);
        Assert.Equal(StylePassOptions.DefaultProviders, style.Providers);
        Assert.Equal(
            (defaults.SplitAboveChars, defaults.BaseTimeout, defaults.TimeoutPer1000Chars, defaults.MaxTimeout, defaults.TotalTimeLimit),
            (style.SplitAboveChars, style.BaseTimeout, style.TimeoutPer1000Chars, style.MaxTimeout, style.TotalTimeLimit));
        Assert.Equal(
            (defaults.MaxTokensBase, defaults.MaxTokensFloor, defaults.MaxTokensCeiling, defaults.MinKeptShare, defaults.HardMinKeptShare),
            (style.MaxTokensBase, style.MaxTokensFloor, style.MaxTokensCeiling, style.MinKeptShare, style.HardMinKeptShare));
        Assert.Equal(
            (defaults.GrowthAllowancePercent, defaults.GrowthAllowanceChars, defaults.QuotationMinWords, defaults.MaxDisclosedLosses, defaults.AlreadyEditedNote),
            (style.GrowthAllowancePercent, style.GrowthAllowanceChars, style.QuotationMinWords, style.MaxDisclosedLosses, style.AlreadyEditedNote));
    }

    [Fact]
    public void The_style_model_has_a_fallback_price()
    {
        var pricing = Shipped().Build().GetSection("Pricing").Get<PricingOptions>()!;

        var price = pricing.Models[ModelMatrix.StyleEditorModel];

        Assert.Equal((1.00m, 15.00m), (price.InputCostPerMillionTokensUsd, price.OutputCostPerMillionTokensUsd));
    }

    [Theory]
    [InlineData("StylePass:ReasoningEffort", "max")]
    [InlineData("StylePass:ReasoningEffort", " MAX ")]
    [InlineData("StylePass:ReasoningEffort", "")]
    [InlineData("Review:MaxVersions", "0")]
    [InlineData("Review:MaxModelCalls", "7")]
    public void An_unusable_value_stops_the_start(string key, string value)
    {
        var configuration = Shipped().AddInMemoryCollection(new Dictionary<string, string?> { [key] = value }).Build();
        using var provider = Provider(configuration);

        var error = Assert.ThrowsAny<Exception>(() => provider.GetRequiredService<IStartupValidator>().Validate());

        var failures = error is AggregateException many ? many.InnerExceptions : [error];
        Assert.All(failures, e => Assert.IsType<OptionsValidationException>(e));
        Assert.Contains(failures, e => e.Message.Contains(key, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("StylePass:ReasoningEffort", "medium")]
    [InlineData("Review:MaxVersions", "1")]
    [InlineData("Review:MaxModelCalls", "8")]
    public void The_lowest_usable_values_start(string key, string value)
    {
        var configuration = Shipped().AddInMemoryCollection(new Dictionary<string, string?> { [key] = value }).Build();
        using var provider = Provider(configuration);

        provider.GetRequiredService<IStartupValidator>().Validate();
    }

    private static ServiceProvider Provider(IConfiguration configuration)
    {
        var services = new ServiceCollection();
        services.Configure<DirectOptions>(configuration.GetSection(DirectOptions.SectionName));
        services.AddReviewSettings(configuration);
        return services.BuildServiceProvider();
    }

    private static IConfigurationBuilder Shipped() =>
        new ConfigurationBuilder()
            .AddJsonFile(Path.Combine(RepoRoot(), "src", "Geef.Atelier.Web", "appsettings.json"), optional: false, reloadOnChange: false);

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Geef.Atelier.slnx")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("The repository root was not found.");
    }
}
