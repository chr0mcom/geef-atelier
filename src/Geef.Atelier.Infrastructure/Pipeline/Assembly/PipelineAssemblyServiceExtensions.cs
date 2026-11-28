using Geef.Atelier.Application.Runs;
using Geef.Atelier.Infrastructure.Pipeline.Review;
using Geef.Atelier.Infrastructure.Pipeline.Review.Assembly;
using Geef.Atelier.Infrastructure.Pipeline.Review.Style;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Geef.Atelier.Infrastructure.Pipeline.Assembly;

/// <summary>DI registration of the pipeline assemblers, their selector and what the review rounds share across runs.</summary>
public static class PipelineAssemblyServiceExtensions
{
    /// <summary>
    /// Registers the assemblers of the path with review rounds and of the direct path, the selector, the process-wide gate of the
    /// model calls, whether the final style edit can run and its check at start.
    /// </summary>
    public static IServiceCollection AddPipelineAssemblers(this IServiceCollection services)
    {
        services.AddSingleton<IPipelineAssembler, ReviewedPipelineAssembler>();
        services.AddSingleton<IPipelineAssembler, DirectPipelineAssembler>();
        services.TryAddSingleton<IPipelineAssemblerSelector, PipelineAssemblerSelector>();
        services.TryAddSingleton<IModelCallGate, ModelCallGate>();
        services.TryAddSingleton<IStylePassAvailability, StylePassAvailability>();
        services.TryAddSingleton<IFinalEditAvailability>(sp => sp.GetRequiredService<IStylePassAvailability>());
        services.AddHostedService<StylePassStartupCheck>();
        return services;
    }
}
