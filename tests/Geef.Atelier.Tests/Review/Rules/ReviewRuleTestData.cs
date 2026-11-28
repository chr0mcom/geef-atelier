using Geef.Atelier.Core.Configuration;
using Geef.Atelier.Core.Domain.Checks;
using Geef.Atelier.Core.Domain.FactCheck;
using Geef.Atelier.Core.Domain.Review;

namespace Geef.Atelier.Tests.Review.Rules;

/// <summary>Invented texts and builders for the tests of the review rules.</summary>
internal static class ReviewRuleTestData
{
    public static ReviewOptions ReviewDefaults => new();

    public static StylePassOptions StyleDefaults => new();

    public static DirectOptions DirectDefaults => new();

    public static FactMaterial Material(string request, IReadOnlyList<FactSource>? files = null,
        IReadOnlyList<FactChange>? changes = null, string? profile = null) =>
        new(request, [], [], profile, files ?? [], FactCheckScope.Full, null, changes);

    public static ReviewCriterion Asked(string id, string requirement, string? quote = null, bool forbids = false) =>
        new(id, CriterionKind.Explicit, requirement, quote ?? requirement, CriterionSources.Advisor, Forbids: forbids);

    public static ReviewCriterion Expected(string id, string requirement) =>
        new(id, CriterionKind.Derived, requirement, null, CriterionSources.Advisor);

    public static ReviewRubric Rubric(params ReviewCriterion[] criteria) =>
        new("E-Mail", null, "Kundin", "Termin bestätigen", criteria, false, null, [], [], RubricOrigin.Advisor);

    public static ProposedRubric Proposed(IReadOnlyList<ProposedCriterion>? criteria = null, ProposedLengthHint? length = null,
        IReadOnlyList<string>? risks = null, IReadOnlyList<string>? advice = null) =>
        new("E-Mail", "Geschäftliche E-Mail", "Eine Kundin", "Sie soll den Termin bestätigen.", criteria ?? [], false, length,
            risks ?? [], advice ?? []);

    public static ReviewFinding Finding(string id, FindingSource source, string? excerpt = null,
        FindingDisposition disposition = FindingDisposition.Hint, FindingImpact impact = FindingImpact.Medium,
        string? criterion = null, string? code = null, string? missing = null, bool checkPoint = false, bool sent = false,
        string problem = "Das passt nicht.", string? excerpt2 = null)
    {
        code ??= source switch
        {
            FindingSource.Requirements => ReviewFindingCodes.Violated,
            FindingSource.Reader => "reader.unclear",
            FindingSource.Facts => FactFindingMetadata.UnsupportedCode,
            _ => DraftCheckCodes.Length,
        };
        var fingerprint = source == FindingSource.Requirements && criterion is not null
            ? $"requirements:{criterion}"
            : $"{source}:{code}:{excerpt ?? missing ?? id}";
        return new ReviewFinding(id, 1, source, code, criterion, excerpt, excerpt2, missing, problem, null, impact, disposition,
            fingerprint, checkPoint, sent);
    }

    public static IReadOnlySet<FindingSource> AllAnswered { get; } = new HashSet<FindingSource>
    {
        FindingSource.Checks, FindingSource.Facts, FindingSource.Requirements, FindingSource.Reader,
    };

    public static RecheckInput Recheck(string before, string after, IReadOnlyList<ReviewFinding>? earlier = null,
        IReadOnlyDictionary<string, FindingStatus>? reported = null, IReadOnlyList<ReviewFinding>? found = null,
        IReadOnlySet<FindingSource>? answered = null, bool repairUsed = false, IReadOnlyList<CriterionVerdict>? verdicts = null,
        IReadOnlyList<DraftCheckResult>? beforeChecks = null, IReadOnlyList<DraftCheckResult>? afterChecks = null,
        string? writingBase = null, OrderConstraints? constraints = null) =>
        new(before, after,
            beforeChecks ?? FindingAcceptance.Checks(before, constraints ?? OrderConstraints.None, false, null),
            afterChecks ?? FindingAcceptance.Checks(after, constraints ?? OrderConstraints.None, false, null),
            earlier ?? [], reported ?? new Dictionary<string, FindingStatus>(), found ?? [], answered ?? AllAnswered, repairUsed,
            verdicts, writingBase, Length: constraints?.Length);

    public static OrderConstraints MaxWords(int max, string quote) =>
        OrderConstraints.None with { Length = new LengthConstraint(LengthUnit.Words, null, max, quote, LengthKind.AtMost) };

    public static string Words(int count, string word = "Wort") => string.Join(' ', Enumerable.Repeat(word, count));
}
