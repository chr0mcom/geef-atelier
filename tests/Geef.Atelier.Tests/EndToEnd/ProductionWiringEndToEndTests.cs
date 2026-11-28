using System.Reflection;
using Geef.Atelier.Application.Crew;
using Geef.Atelier.Application.Orders;
using Geef.Atelier.Application.Providers;
using Geef.Atelier.Application.Security;
using Geef.Atelier.Application.Sources;
using Geef.Atelier.Core.Notifications;
using Geef.Atelier.Core.Persistence;
using Geef.Atelier.Core.Persistence.Orders;
using Geef.Atelier.Core.Persistence.Sources;
using Geef.Atelier.Infrastructure.Llm;
using Geef.Atelier.Infrastructure.Pipeline.Assembly;
using Geef.Atelier.Infrastructure.Pipeline.Review;
using Geef.Atelier.Infrastructure.Pipeline.Review.Assembly;
using Geef.Atelier.Infrastructure.Pipeline.Review.Style;
using Geef.Atelier.Infrastructure.Sources;
using Geef.Atelier.Tests.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace Geef.Atelier.Tests.EndToEnd;

/// <summary>
/// The production wiring through <c>Program</c> (review finding A11 of Etappe 0): every class that falls back to the
/// built-in <see cref="EnvReferencePolicy.Default"/> when no policy is passed actually receives the configured
/// policy from the container, so <c>EnvReference:Allowed</c> is never silently ignored. The orchestrator requires the
/// grounding provider factory, so a missing registration fails at start instead of dropping sources silently. The
/// services of the orders and sources (Etappe 1) are registered, and the optional ones are actually injected.
/// </summary>
[Collection(EndToEndCollection.Name)]
[Trait("Category", "EndToEnd")]
public sealed class ProductionWiringEndToEndTests(PostgresFixture postgres)
{
    [Fact]
    public async Task Every_env_reference_consumer_uses_the_configured_policy()
    {
        await using var host = await AtelierEndToEndHost.StartAsync(postgres);
        var configured = host.Services.GetRequiredService<IEnvReferencePolicy>();
        Assert.NotSame(EnvReferencePolicy.Default, configured);

        await using var scope = host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var consumers = new object[]
        {
            services.GetRequiredService<IProviderService>(),
            services.GetRequiredService<ILlmClientResolver>(),
            services.GetRequiredService<IModelCatalog>(),
            services.GetRequiredService<IStylePassAvailability>(),
        };

        Assert.All(consumers, consumer => Assert.Same(configured, PolicyOf(consumer)));
    }

    [Fact]
    public async Task The_orchestrator_and_the_research_client_come_from_the_container()
    {
        await using var host = await AtelierEndToEndHost.StartAsync(postgres);

        Assert.NotNull(host.Services.GetRequiredService<Geef.Atelier.Web.Services.RunOrchestratorService>());
        Assert.NotNull(host.Services.GetRequiredService<Microsoft.Extensions.Options.IOptions<Geef.Atelier.Infrastructure.Research.TavilyOptions>>().Value);
        Assert.Equal([typeof(ReviewedPipelineAssembler), typeof(DirectPipelineAssembler)], Assemblers(host));
    }

    [Fact]
    public async Task The_order_and_source_services_are_registered_and_wired()
    {
        await using var host = await AtelierEndToEndHost.StartAsync(postgres);
        await using var scope = host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;

        var orderService = services.GetRequiredService<IOrderService>();
        Assert.NotNull(services.GetRequiredService<ISourceIntakeService>());
        Assert.NotNull(services.GetRequiredService<IOrderExportService>());
        Assert.NotNull(services.GetRequiredService<IOrderBriefComposer>());
        Assert.NotNull(services.GetRequiredService<IOrderRepository>());
        Assert.NotNull(services.GetRequiredService<ISourceRepository>());
        Assert.NotNull(services.GetRequiredService<IRunReportWriter>());
        var notifier = services.GetRequiredService<IOrderNotifier>();
        Assert.IsType<Geef.Atelier.Web.Notifications.LiveRunNotifier>(notifier);

        Assert.NotNull(orderService);
        Assert.NotNull(host.Services.GetRequiredService<IPipelineAssemblerSelector>());
        Assert.Equal([typeof(ReviewedPipelineAssembler), typeof(DirectPipelineAssembler)], Assemblers(host));
        Assert.Same(host.Services.GetRequiredService<IModelCallGate>(), host.Services.GetRequiredService<IModelCallGate>());
        Assert.Null(host.Services.GetRequiredService<IStylePassAvailability>().UnavailableReason);
        Assert.True(await host.Services.GetRequiredService<Geef.Atelier.Application.Runs.IFinalEditAvailability>().CanRunAsync());
        Assert.Single(host.Services.GetServices<Microsoft.Extensions.Hosting.IHostedService>().OfType<StylePassStartupCheck>());

        Assert.Single(host.Services.GetServices<Microsoft.Extensions.Hosting.IHostedService>().OfType<SourceCleanupBackgroundService>());
    }

    private static IEnumerable<Type> Assemblers(AtelierEndToEndHost host) =>
        host.Services.GetServices<IPipelineAssembler>().OrderByDescending(a => a.Priority).Select(a => a.GetType()).ToList();

    private static IEnvReferencePolicy? PolicyOf(object consumer)
    {
        var field = consumer.GetType()
            .GetFields(BindingFlags.Instance | BindingFlags.NonPublic)
            .SingleOrDefault(f => typeof(IEnvReferencePolicy).IsAssignableFrom(f.FieldType));
        Assert.True(field is not null, $"{consumer.GetType().Name} has no env reference policy field.");
        return (IEnvReferencePolicy?)field!.GetValue(consumer);
    }
}
