using System.Security.Cryptography;
using System.Text;
using Geef.Atelier.Core.Domain.Checks;
using Geef.Atelier.Core.Domain.Writing;

namespace Geef.Atelier.Core.Domain.Review;

/// <summary>Identities of checks and findings that stay the same across versions of a text.</summary>
internal static class CheckKeys
{
    /// <summary>
    /// Every result with its key: the code, the passage of the request it checks and its position among the results of that code.
    /// The checks come in the order of the rules, so the key is the same for every version of a text.
    /// </summary>
    public static IReadOnlyList<(string Key, DraftCheckResult Result)> Of(IReadOnlyList<DraftCheckResult> results)
    {
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        var keyed = new List<(string, DraftCheckResult)>(results.Count);
        foreach (var result in results)
        {
            counts.TryGetValue(result.Code, out var index);
            counts[result.Code] = index + 1;
            var rule = result.Code is DraftCheckCodes.Arithmetic ? string.Empty : result.Quote;
            keyed.Add((Fingerprint(FindingSource.Checks, result.Code, $"{index}|{rule}"), result));
        }
        return keyed;
    }

    /// <summary><c>{source}:{code}:{hash of the passage}</c>.</summary>
    public static string Fingerprint(FindingSource source, string code, string? passage)
    {
        var normalized = QuoteVerifier.Normalize(passage ?? string.Empty).ToLowerInvariant();
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(normalized)))[..12];
        return $"{source.ToString().ToLowerInvariant()}:{code}:{hash}";
    }
}
