using System.Security.Cryptography;
using System.Text;
using Geef.Atelier.Core.Domain.FactCheck;
using Geef.Atelier.Core.Domain.Review;
using Geef.Atelier.Core.Domain.Review.Style;
using Geef.Sdk.Context;
using Geef.Sdk.Results;

namespace Geef.Atelier.Infrastructure.Pipeline.Review.Style;

/// <summary>What the two reviewers of a style round share: the iteration, and the mapping of their results to the SDK.</summary>
internal static class StyleReviewResults
{
    /// <summary>Category of the findings of a style round.</summary>
    public const string FindingCategory = "style-check";

    /// <summary>The iteration of the run in <paramref name="context"/>; 1 when it is missing.</summary>
    public static int Iteration(IRunContext context) =>
        context.TryGet(GeefKeys.CurrentIteration, out var current) && current > 0 ? current : 1;

    /// <summary>A rejected violation: it makes a section fall back or the whole attempt fail.</summary>
    public static Finding Violation(string reviewer, StyleViolation violation)
    {
        var where = violation.Section == StyleViolation.WholeText ? "whole text" : $"section {violation.Section + 1}";
        var message = new StringBuilder($"The style edit did not pass the check '{violation.Category}' ({where}).");
        if (!string.IsNullOrWhiteSpace(violation.Original))
            message.Append($" Before: \"{violation.Original}\".");
        if (!string.IsNullOrWhiteSpace(violation.Found))
            message.Append($" After: \"{violation.Found}\".");
        return Create(reviewer, violation.Category, message.ToString(), violation.Original ?? violation.Found,
            $"{violation.Section}:{violation.Original}:{violation.Found}", FindingSeverity.Error, FindingDisposition.Blocking,
            FindingImpact.High);
    }

    /// <summary>A loss that is only disclosed.</summary>
    public static Finding Disclosure(string reviewer, string loss) =>
        Create(reviewer, StyleViolationCategories.Lost, $"The style edit left out: {loss}", loss, loss, FindingSeverity.Info,
            FindingDisposition.Hint, FindingImpact.Low);

    /// <summary>A result of a reviewer of a style round.</summary>
    public static ReviewResult Result(string reviewer, ReviewDecision decision, IReadOnlyList<Finding> findings, TimeSpan duration) => new()
    {
        ReviewerName = reviewer,
        Decision = decision,
        Findings = [.. findings],
        Duration = duration,
    };

    private static Finding Create(string reviewer, string code, string message, string? quote, string key, FindingSeverity severity,
        FindingDisposition disposition, FindingImpact impact)
    {
        var metadata = new Dictionary<string, object>
        {
            [FactFindingMetadata.Code] = code,
            [ReviewFindingMetadata.Disposition] = disposition.ToString(),
            [ReviewFindingMetadata.Impact] = impact.ToString(),
        };
        if (!string.IsNullOrWhiteSpace(quote))
            metadata[FactFindingMetadata.Quote] = quote;
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"{code}:{key}"));
        return new Finding
        {
            ReviewerName = reviewer,
            Fingerprint = $"{reviewer}:{code}:{Convert.ToBase64String(hash)[..12]}",
            Message = message,
            Severity = severity,
            Category = FindingCategory,
            ArtifactReference = "draft",
            Metadata = metadata,
        };
    }
}
