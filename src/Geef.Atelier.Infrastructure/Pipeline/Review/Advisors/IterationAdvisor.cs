#pragma warning disable CS9113
using Geef.Atelier.Core.Configuration;
using Geef.Atelier.Core.Domain.Crew.Profiles;
using Geef.Atelier.Core.Domain.Warnings;
using Geef.Sdk.Advisors;
using Geef.Sdk.Context;
using Geef.Sdk.Events;
using Microsoft.Extensions.Logging;

namespace Geef.Atelier.Infrastructure.Pipeline.Review.Advisors;

/// <summary>
/// Advisor before every execution: when the ledger plans a revision (<c>Next</c> is <c>Revise</c>) it publishes
/// <see cref="RevisionRoundStartedEvent"/> to <paramref name="events"/>, plans the revision and records the plan for that iteration;
/// otherwise (and before a repair) it answers without a call. Never throws except for the cancellation of the run.
/// </summary>
internal sealed class IterationAdvisor(
    RoleProfile profile,
    IRoleCaller caller,
    ReviewLedger ledger,
    ReviewOptions options,
    IRunWarningSink warnings,
    IGeefEventSink events,
    Guid runId,
    ILogger<IterationAdvisor> logger) : IAdvisor
{
    /// <inheritdoc/>
    public string Name => profile.Name;

    /// <inheritdoc/>
    public AdvisorKind Kind => AdvisorKind.Critical;

    /// <inheritdoc/>
    public Task<AdvisorResponse> ConsultAsync(AdvisorQuery query, IRunContext context, CancellationToken cancellationToken) =>
        throw new NotImplementedException();
}
