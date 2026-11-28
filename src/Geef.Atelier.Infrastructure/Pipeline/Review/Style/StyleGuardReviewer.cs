#pragma warning disable CS9113
using Geef.Atelier.Core.Configuration;
using Geef.Atelier.Core.Domain.Crew;
using Geef.Sdk.Context;
using Geef.Sdk.Providers;
using Geef.Sdk.Results;
using Microsoft.Extensions.Logging;

namespace Geef.Atelier.Infrastructure.Pipeline.Review.Style;

/// <summary>
/// The checks of a style round without a model: builds the sections of the attempt, checks each and records the
/// <see cref="StyleGuardResult"/>. Runs before the fidelity comparison. The checks of the assembled text belong to the settlement.
/// For an attempt that was not answered it returns <see cref="ReviewDecision.NotApplicable"/> and records nothing.
/// </summary>
internal sealed class StyleGuardReviewer(StylePassOptions options, IStyleLedger ledger, ILogger<StyleGuardReviewer> logger) : IReviewer
{
    /// <inheritdoc/>
    public string Name => SystemCrew.StyleGuardName;

    /// <inheritdoc/>
    public int Priority => 0;

    /// <inheritdoc/>
    public Task<ReviewResult> ReviewAsync(IRunContext context, CancellationToken cancellationToken) => throw new NotImplementedException();
}
