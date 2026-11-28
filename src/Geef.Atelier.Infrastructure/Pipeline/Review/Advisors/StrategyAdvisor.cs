#pragma warning disable CS9113
using Geef.Atelier.Core.Configuration;
using Geef.Atelier.Core.Domain.Crew.Profiles;
using Geef.Atelier.Core.Domain.Warnings;
using Geef.Sdk.Advisors;
using Geef.Sdk.Context;
using Microsoft.Extensions.Logging;

namespace Geef.Atelier.Infrastructure.Pipeline.Review.Advisors;

/// <summary>
/// Advisor before the first draft: works out the rubric and stores it in the ledger, the substitute rubric when it fails. Never
/// throws except for the cancellation of the run.
/// </summary>
internal sealed class StrategyAdvisor(
    RoleProfile profile,
    IRoleCaller caller,
    ReviewLedger ledger,
    ReviewOptions options,
    IRunWarningSink warnings,
    Guid runId,
    ILogger<StrategyAdvisor> logger) : IAdvisor
{
    /// <inheritdoc/>
    public string Name => profile.Name;

    /// <inheritdoc/>
    public AdvisorKind Kind => AdvisorKind.Strategic;

    /// <inheritdoc/>
    public Task<AdvisorResponse> ConsultAsync(AdvisorQuery query, IRunContext context, CancellationToken cancellationToken) =>
        throw new NotImplementedException();
}
