using System.Text.RegularExpressions;
using Geef.Atelier.Core.Domain.Writing;

namespace Geef.Atelier.Core.Domain.Review.Style;

/// <summary>What still holds for the delivered text after the style edit.</summary>
public static partial class DeliveredFacts
{
    private const int MinReferenceChars = 4;

    [GeneratedRegex(@"„([^„“”""\r\n]{1,400})[“”""]|“([^“”\r\n]{1,400})”|""([^""\r\n]{1,400})""|«([^«»\r\n]{1,400})»|»([^«»\r\n]{1,400})«|(?<!\p{L})‚([^‚‘’\r\n]{1,400})[‘’]|(?<![\p{L}\p{N}])'([^'\r\n]{1,400})'(?![\p{L}\p{N}])",
        RegexOptions.CultureInvariant, 250)]
    private static partial Regex QuotedPassage();

    /// <summary>
    /// The verdicts for the delivered text: a met verdict whose passage no longer stands word for word becomes <c>met_before_edit</c>.
    /// </summary>
    public static IReadOnlyList<CriterionVerdict> VerdictsAfterEdit(IReadOnlyList<CriterionVerdict> verdicts, string delivered)
    {
        ArgumentNullException.ThrowIfNull(verdicts);
        return
        [
            .. verdicts.Select(v => v.Verdict == CriterionVerdictValues.Met && !string.IsNullOrWhiteSpace(v.EvidenceExcerpt)
                    && !Stands(delivered, v.EvidenceExcerpt)
                ? v with { Verdict = CriterionVerdictValues.MetBeforeEdit }
                : v),
        ];
    }

    /// <summary>Paragraphs that the change had left as they were and the delivered text words differently or no longer has.</summary>
    public static int RewordedOutsideChange(string seed, string champion, string delivered)
    {
        var untouched = Paragraphs.Of(champion).Select(p => p.Text).ToList();
        var known = Paragraphs.Of(seed).Select(p => p.Text)
            .GroupBy(t => t, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);
        var left = Paragraphs.Of(delivered).Select(p => p.Text)
            .GroupBy(t => t, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);

        var reworded = 0;
        foreach (var paragraph in untouched)
        {
            if (!Take(known, paragraph))
                continue;
            if (!Take(left, paragraph))
                reworded++;
        }
        return reworded;
    }

    /// <summary>The notes of the writer that name a passage or placeholder of the checked text that the delivered text no longer has.</summary>
    public static IReadOnlyList<string> NotesReferringToRemovedText(WriterNotes notes, string champion, string delivered)
    {
        ArgumentNullException.ThrowIfNull(notes);
        return
        [
            .. notes.Assumptions.Concat(notes.OpenPoints)
                .Where(note => References(note).Any(reference => Stands(champion, reference) && !Stands(delivered, reference))),
        ];
    }

    private static IEnumerable<string> References(string note)
    {
        foreach (Match match in QuotedPassage().Matches(note))
        {
            var inner = match.Groups.Cast<Group>().Skip(1).First(g => g.Success).Value.Trim().TrimEnd('.', ',', ';', ':');
            if (inner.Length >= MinReferenceChars)
                yield return inner;
        }
        foreach (var placeholder in Checks.DraftCheckEvaluator.FindPlaceholders(note))
            yield return placeholder;
    }

    private static bool Stands(string text, string passage) => QuoteMatcher.Locate(text, passage) is { Found: true, Exact: true };

    private static bool Take(Dictionary<string, int> counts, string key)
    {
        if (!counts.TryGetValue(key, out var count) || count == 0)
            return false;
        counts[key] = count - 1;
        return true;
    }
}
