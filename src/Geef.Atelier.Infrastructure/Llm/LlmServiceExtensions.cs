using Geef.Atelier.Application.Crew;
using Geef.Atelier.Core.Configuration;
using Geef.Atelier.Infrastructure.Crew;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace Geef.Atelier.Infrastructure.Llm;

/// <summary>DI registration for the multi-provider LLM infrastructure.</summary>
public static class LlmServiceExtensions
{
    /// <summary>
    /// Registers <see cref="ILlmClientResolver"/>, <see cref="IModelCatalog"/>, a shared named HttpClient "llm" and the client of
    /// the final style edit ("llm-style"). Returns the <see cref="IHttpClientBuilder"/> of "llm" so callers can chain resilience
    /// handlers; "llm-style" never gets one.
    /// </summary>
    public static IHttpClientBuilder AddLlmClient(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.Configure<LlmOptions>(configuration.GetSection("Llm"));
        services.Configure<CliProxyOptions>(configuration.GetSection("CliProxy"));
        services.Configure<ModelCatalogOptions>(configuration.GetSection(ModelCatalogOptions.SectionName));
        services.AddSingleton<ILlmClientResolver, LlmClientResolver>();
        services.AddMemoryCache();
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<ICliModelSource, CliProxyModelSource>();
        services.AddSingleton<IModelCatalog, ModelCatalog>();

        services.AddHttpClient(HttpClientNames.CliProxyModels, ConfigureModelProbeClient);
        services.AddHttpClient(HttpClientNames.LlmStyle, ConfigureStyleClient);

        return services.AddHttpClient(HttpClientNames.Llm, client =>
        {
            AddAttributionHeaders(client);
            client.Timeout = TimeSpan.FromMinutes(30);
        });
    }

    private static void AddAttributionHeaders(HttpClient client)
    {
        client.DefaultRequestHeaders.Add("HTTP-Referer", "https://github.com/chr0mcom/geef-atelier");
        client.DefaultRequestHeaders.Add("X-Title", "Geef.Atelier");
    }

    /// <summary>
    /// Configures the client of the final style edit. Each call has its own time limit through the caller's cancellation token; the
    /// transport cap sits above all of them together.
    /// </summary>
    private static void ConfigureStyleClient(IServiceProvider services, HttpClient client)
    {
        AddAttributionHeaders(client);
        client.Timeout = services.GetRequiredService<IOptions<StylePassOptions>>().Value.TotalTimeLimit + TimeSpan.FromSeconds(30);
    }

    /// <summary>
    /// Configures the model-probe client. Its cap must sit ABOVE the largest per-attempt budget:
    /// a transport cap below a budget makes that budget silently ineffective, so the order
    /// Interactive &lt; Refresh &lt; WarmUp &lt; cap has to hold.
    /// </summary>
    private static void ConfigureModelProbeClient(IServiceProvider services, HttpClient client)
    {
        var options = services.GetRequiredService<IOptions<ModelCatalogOptions>>().Value;
        var largestBudget = Math.Max(
            options.WarmUpTimeoutSeconds,
            Math.Max(options.RefreshTimeoutSeconds, options.InteractiveTimeoutSeconds));

        client.Timeout = TimeSpan.FromSeconds(Math.Max(1, largestBudget) + 30);
    }
}
