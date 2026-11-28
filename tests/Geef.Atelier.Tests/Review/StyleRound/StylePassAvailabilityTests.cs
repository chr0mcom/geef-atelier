using Geef.Atelier.Application.Providers;
using Geef.Atelier.Application.Security;
using Geef.Atelier.Core.Configuration;
using Geef.Atelier.Core.Domain.Providers;
using Geef.Atelier.Core.Domain.Review.Style;
using Geef.Atelier.Infrastructure.Llm;
using Geef.Atelier.Infrastructure.Pipeline.Review.Style;
using Geef.Atelier.Tests.Research;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Geef.Atelier.Tests.Review.StyleRound;

public sealed class StylePassAvailabilityTests
{
    private sealed class FakeEnv(string? value) : IEnvReferencePolicy
    {
        public List<string?> ReadNames { get; } = [];

        public bool IsAllowed(string? name) => true;

        public void EnsureAllowed(string? name, string field)
        {
        }

        public string? Read(string? name, string usage)
        {
            ReadNames.Add(name);
            return value;
        }
    }

    private sealed class SystemOnlyProviders : IProviderService
    {
        public Task<Provider?> GetByNameAsync(string name, CancellationToken ct = default) =>
            Task.FromResult(SystemProviders.ProvidersByName.GetValueOrDefault(name));

        public Task<IReadOnlyList<Provider>> ListAsync(bool includeInactive = false, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<Provider> CreateCustomAsync(Provider provider, CancellationToken ct = default) => throw new NotSupportedException();

        public Task<Provider> UpdateCustomAsync(string name, Provider provider, CancellationToken ct = default) => throw new NotSupportedException();

        public Task DeleteCustomAsync(string name, CancellationToken ct = default) => throw new NotSupportedException();

        public Task SetActiveAsync(string name, bool isActive, CancellationToken ct = default) => throw new NotSupportedException();
    }

    private static StylePassAvailability Availability(string? key, StylePassMode mode = StylePassMode.On, FakeEnv? env = null)
    {
        var services = new ServiceCollection().AddScoped<IProviderService, SystemOnlyProviders>().BuildServiceProvider();
        return new StylePassAvailability(Options.Create(new StylePassOptions { Mode = mode }),
            services.GetRequiredService<IServiceScopeFactory>(), Options.Create(new LlmOptions()), env ?? new FakeEnv(key));
    }

    [Fact]
    public void With_a_key_the_style_edit_runs()
    {
        var env = new FakeEnv("sk-test");

        Assert.Null(Availability(null, env: env).UnavailableReason);
        Assert.Equal("LLM_OPENROUTER_API_KEY", Assert.Single(env.ReadNames));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void Without_a_key_it_is_not_set_up(string? key) =>
        Assert.Equal(StylePassReasons.NotConfigured, Availability(key).UnavailableReason);

    [Fact]
    public void Switched_off_wins_over_a_missing_key() =>
        Assert.Equal(StylePassReasons.SwitchedOff, Availability(null, StylePassMode.Off).UnavailableReason);

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("max")]
    [InlineData(" MAX ")]
    public async Task The_start_rejects_an_empty_effort_and_max(string effort)
    {
        var check = new StylePassStartupCheck(Options.Create(new StylePassOptions { ReasoningEffort = effort }), Availability("sk-test"),
            new RecordingLogger<StylePassStartupCheck>());

        await Assert.ThrowsAsync<InvalidOperationException>(() => check.StartAsync(default));
    }

    [Fact]
    public async Task The_start_warns_with_the_name_of_the_missing_variable()
    {
        var logger = new RecordingLogger<StylePassStartupCheck>();
        var check = new StylePassStartupCheck(Options.Create(new StylePassOptions()), Availability(null), logger);

        await check.StartAsync(default);

        var entry = Assert.Single(logger.Entries);
        Assert.Equal(LogLevel.Warning, entry.Level);
        Assert.Contains("LLM_OPENROUTER_API_KEY", entry.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("sk-test", StylePassMode.On)]
    [InlineData(null, StylePassMode.Off)]
    public async Task The_start_is_silent_when_set_up_or_switched_off(string? key, StylePassMode mode)
    {
        var logger = new RecordingLogger<StylePassStartupCheck>();
        var check = new StylePassStartupCheck(Options.Create(new StylePassOptions { Mode = mode }), Availability(key, mode), logger);

        await check.StartAsync(default);

        Assert.Empty(logger.Entries);
    }
}
