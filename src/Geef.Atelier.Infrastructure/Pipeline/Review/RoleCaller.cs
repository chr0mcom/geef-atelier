#pragma warning disable CS9113
using Geef.Atelier.Application.Pricing;
using Geef.Atelier.Core.Domain.Crew.Models;
using Geef.Atelier.Infrastructure.Llm;
using Microsoft.Extensions.Logging;

namespace Geef.Atelier.Infrastructure.Pipeline.Review;

/// <summary>
/// <see cref="IRoleCaller"/> over the gateway for one run. <paramref name="slotFallback"/> is the substitute rule
/// (<see cref="SlotFallback.For"/> in production), <paramref name="domain"/> the model domain of the run.
/// </summary>
internal sealed class RoleCaller(
    ILlmClientResolver resolver,
    IModelCallGate gate,
    IRunBudget budget,
    Func<ModelSlot, string, ModelDomain, ModelCandidate?> slotFallback,
    ModelDomain domain,
    IPricingCatalog? pricing,
    ICostAccumulator? costs,
    ILogger<RoleCaller> logger) : IRoleCaller
{
    /// <inheritdoc/>
    public Task<RoleResult<T>> CallAsync<T>(RoleCall call, Func<string, T?> parse, CancellationToken ct) where T : class =>
        throw new NotImplementedException();
}
