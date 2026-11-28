using Geef.Atelier.Core.Configuration;
using Geef.Atelier.Core.Domain.Writing;

namespace Geef.Atelier.Core.Domain.Review.Style;

/// <summary>Checks the differences the fidelity comparison reports.</summary>
public static class FidelityFindingFilter
{
    private const double ProtectedShare = 0.8;
    private const string OtherCategory = "other";

    private static readonly HashSet<string> LossCategories = new(StringComparer.Ordinal)
    {
        "figure", "name", "date", "step", "condition", "restriction", "commitment", "request", "example", "definition", "position",
    };

    /// <summary>
    /// The accepted violations, the losses that are only disclosed, the number of dropped reports and among them the number of
    /// reports that could not be checked because their passages could not be found or named nothing the code knows; a dropped report
    /// that the code could check and refute does not count as unverifiable.
    /// <paramref name="sections"/> are the sections that were compared, in the order in which they were numbered in the request:
    /// <see cref="FidelityDifference.Part"/> <c>n</c> is <c>sections[n - 1]</c> and 0 the whole text. A violation carries the
    /// <see cref="StyleSection.Index"/> of its section, or <see cref="StyleViolation.WholeText"/>.
    /// <paramref name="keepOrDrop"/> are the protected passages.
    /// </summary>
    public static (IReadOnlyList<StyleViolation> Violations, IReadOnlyList<string> Disclosed, int Dropped, int Unverifiable) Apply(
        IReadOnlyList<FidelityDifference> proposed, IReadOnlyList<StyleSection> sections, string original,
        ReviewRubric rubric, IReadOnlyList<string> keepOrDrop, StylePassOptions options)
    {
        ArgumentNullException.ThrowIfNull(proposed);
        ArgumentNullException.ThrowIfNull(sections);
        ArgumentNullException.ThrowIfNull(rubric);
        ArgumentNullException.ThrowIfNull(keepOrDrop);
        ArgumentNullException.ThrowIfNull(options);

        var violations = new List<StyleViolation>();
        var disclosed = new List<string>();
        var dropped = 0;
        var unverifiable = 0;
        var editedText = string.Join(StyleSplitter.PieceSeparator, sections.Select(s => s.Edited));

        void Unverifiable()
        {
            dropped++;
            unverifiable++;
        }

        void Violate(string category, string? before, string? after, int section)
        {
            var violation = new StyleViolation(category, before, after, section);
            if (!violations.Contains(violation))
                violations.Add(violation);
        }

        foreach (var difference in proposed)
        {
            if (difference is null)
            {
                Unverifiable();
                continue;
            }

            switch (difference.Kind?.Trim().ToLowerInvariant())
            {
                case StyleViolationCategories.Changed:
                {
                    var before = Find(sections, difference.Part, difference.OriginalQuote, s => s.Original);
                    var after = Find(sections, difference.Part, difference.EditedQuote, s => s.Edited);
                    if (before is null || after is null)
                    {
                        Unverifiable();
                        break;
                    }
                    if (SameWords(before.Value.Excerpt, after.Value.Excerpt))
                    {
                        dropped++;
                        break;
                    }
                    Violate(StyleViolationCategories.Changed, before.Value.Excerpt, after.Value.Excerpt, after.Value.Section.Index);
                    if (before.Value.Section.Index != after.Value.Section.Index)
                        Violate(StyleViolationCategories.Changed, before.Value.Excerpt, after.Value.Excerpt, before.Value.Section.Index);
                    break;
                }
                case StyleViolationCategories.Added:
                {
                    var after = Find(sections, difference.Part, difference.EditedQuote, s => s.Edited);
                    var item = difference.NewItem?.Trim();
                    if (after is null || string.IsNullOrEmpty(item))
                    {
                        Unverifiable();
                        break;
                    }
                    if (QuoteMatcher.Locate(original, item) is { Found: true, Exact: true })
                    {
                        dropped++;
                        break;
                    }
                    Violate(StyleViolationCategories.Added, null, after.Value.Excerpt, after.Value.Section.Index);
                    break;
                }
                case StyleViolationCategories.Lost:
                {
                    var before = Find(sections, difference.Part, difference.OriginalQuote, s => s.Original);
                    if (before is null)
                    {
                        Unverifiable();
                        break;
                    }
                    if (QuoteMatcher.Locate(editedText, before.Value.Excerpt).Found)
                    {
                        dropped++;
                        break;
                    }
                    var excerpt = before.Value.Excerpt;
                    if (IsProtectedPassage(excerpt, keepOrDrop, editedText))
                        break;
                    var category = difference.Category?.Trim().ToLowerInvariant() ?? OtherCategory;
                    if (LossCategories.Contains(category))
                        Violate(StyleViolationCategories.Lost, excerpt, null, before.Value.Section.Index);
                    else if (disclosed.Contains(excerpt, StringComparer.Ordinal))
                        dropped++;
                    else if (disclosed.Count < options.MaxDisclosedLosses)
                        disclosed.Add(excerpt);
                    else
                        Violate(StyleViolationCategories.Lost, excerpt, null, before.Value.Section.Index);
                    break;
                }
                case StyleViolationCategories.RequirementBroken:
                {
                    var id = difference.Criterion?.Trim().TrimStart('[').Split(' ', ']')[0];
                    var criterion = rubric.Criteria.FirstOrDefault(c => string.Equals(c.Id, id, StringComparison.OrdinalIgnoreCase));
                    if (criterion is null)
                    {
                        Unverifiable();
                        break;
                    }
                    if (criterion.Kind != CriterionKind.Explicit || RubricRules.IsKeepRest(criterion))
                    {
                        dropped++;
                        break;
                    }
                    var after = Find(sections, difference.Part, difference.EditedQuote, s => s.Edited);
                    if (after is not null)
                        Violate(StyleViolationCategories.RequirementBroken, criterion.Requirement, after.Value.Excerpt, after.Value.Section.Index);
                    else if (!string.IsNullOrWhiteSpace(difference.Missing))
                        Violate(StyleViolationCategories.RequirementBroken, criterion.Requirement, difference.Missing.Trim(), StyleViolation.WholeText);
                    else
                        Unverifiable();
                    break;
                }
                default:
                    Unverifiable();
                    break;
            }
        }

        return (violations, disclosed, dropped, unverifiable);
    }

    private static (StyleSection Section, string Excerpt)? Find(IReadOnlyList<StyleSection> sections, int part, string? quote,
        Func<StyleSection, string> side)
    {
        if (string.IsNullOrWhiteSpace(quote))
            return null;
        var named = part >= 1 && part <= sections.Count ? sections[part - 1] : null;
        var order = named is null ? sections : sections.Where(s => !ReferenceEquals(s, named)).Prepend(named);
        (StyleSection, string)? loose = null;
        foreach (var section in order)
        {
            var hit = QuoteMatcher.Locate(side(section), quote);
            if (hit is { Found: true, Exact: true })
                return (section, hit.Excerpt!);
            if (hit.Found)
                loose ??= (section, hit.Excerpt!);
        }
        return loose;
    }

    private static bool SameWords(string left, string right) =>
        string.Equals(QuoteVerifier.Normalize(left), QuoteVerifier.Normalize(right), StringComparison.Ordinal);

    private static bool IsProtectedPassage(string lost, IReadOnlyList<string> keepOrDrop, string editedText)
    {
        var words = DraftWords(lost);
        return keepOrDrop.Where(p => !string.IsNullOrWhiteSpace(p) && !QuoteMatcher.Locate(editedText, p).Found)
            .Any(passage => QuoteMatcher.Locate(passage, lost) is { Found: true, Exact: true }
                || QuoteMatcher.Locate(lost, passage) is { Found: true, Exact: true } && DraftWords(passage) >= words * ProtectedShare);
    }

    private static int DraftWords(string text) => Checks.DraftCheckEvaluator.CountWords(text);
}
