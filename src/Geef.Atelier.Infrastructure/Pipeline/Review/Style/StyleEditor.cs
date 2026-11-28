#pragma warning disable CS9113
using Geef.Atelier.Application.Pricing;
using Geef.Atelier.Core.Configuration;
using Geef.Atelier.Core.Domain.Crew.Profiles;
using Geef.Atelier.Infrastructure.Llm;
using Microsoft.Extensions.Logging;

namespace Geef.Atelier.Infrastructure.Pipeline.Review.Style;

/// <summary>
/// <see cref="IStyleEditor"/> over OpenRouter and the client without automatic retries, one instance per run. The prompt is the
/// embedded resource <see cref="PromptResourceName"/> (any <c>*.md</c> file of this folder is embedded under this naming).
/// </summary>
internal sealed class StyleEditor(
    RoleProfile profile,
    ILlmClientResolver resolver,
    IModelCallGate gate,
    IRunBudget budget,
    IStyleLedger ledger,
    StylePassOptions options,
    IPricingCatalog? pricing,
    ICostAccumulator? costs,
    ILogger<StyleEditor> logger) : IStyleEditor
{
    /// <summary>Name of the embedded prompt file.</summary>
    public const string PromptResourceName = "Geef.Atelier.Infrastructure.Pipeline.Review.Style.lektorat.de.md";

    /// <inheritdoc/>
    public Task<StyleAttempt> EditAsync(StyleEditInput input, CancellationToken ct) => throw new NotImplementedException();
}
