using System.Text.Json.Serialization;

namespace Geef.Atelier.Core.Domain.Review;

/// <summary>
/// The structured answers of the model roles as they came, before any rule looked at them. The parser of each role guarantees that
/// no list is <c>null</c>; an answer without a required list is unusable and never reaches the rules.
/// </summary>
public sealed record ProposedRubric(
    [property: JsonPropertyName("text_type")] string TextType,
    [property: JsonPropertyName("lektorat_textsorte")] string? LektoratTextsorte,
    [property: JsonPropertyName("reader")] string Reader,
    [property: JsonPropertyName("purpose")] string Purpose,
    [property: JsonPropertyName("criteria")] IReadOnlyList<ProposedCriterion> Criteria,
    [property: JsonPropertyName("structure_fixed")] bool StructureFixed,
    [property: JsonPropertyName("length_hint")] ProposedLengthHint? LengthHint,
    [property: JsonPropertyName("risks")] IReadOnlyList<string> Risks,
    [property: JsonPropertyName("advice")] IReadOnlyList<string> Advice);

/// <summary>
/// A criterion as the strategy advisor proposed it; <see cref="Kind"/> is <c>explicit</c> or <c>derived</c>, <see cref="Forbids"/>
/// says that it only rules something out, so that no passage of a text can show that it is met.
/// </summary>
public sealed record ProposedCriterion(
    [property: JsonPropertyName("kind")] string Kind,
    [property: JsonPropertyName("requirement")] string Requirement,
    [property: JsonPropertyName("quote")] string? Quote,
    [property: JsonPropertyName("forbids")] bool Forbids = false);

/// <summary>A length the strategy advisor found; <see cref="Unit"/> is <c>minutes</c>, <c>pages</c>, <c>words</c> or <c>characters</c>.</summary>
public sealed record ProposedLengthHint(
    [property: JsonPropertyName("unit")] string Unit,
    [property: JsonPropertyName("min")] double? Min,
    [property: JsonPropertyName("max")] double? Max,
    [property: JsonPropertyName("quote")] string Quote);

/// <summary>Answer of the requirements review.</summary>
public sealed record RequirementsAnswer(
    [property: JsonPropertyName("verdicts")] IReadOnlyList<ProposedVerdict> Verdicts,
    [property: JsonPropertyName("extra")] IReadOnlyList<ProposedExtraRequirement> Extra,
    [property: JsonPropertyName("coverage")] IReadOnlyList<ProposedCoverageGap> Coverage,
    [property: JsonPropertyName("earlier")] IReadOnlyList<ProposedEarlierStatus> Earlier);

/// <summary>Verdict about one criterion; <see cref="Verdict"/> is <c>met</c>, <c>violated</c> or <c>unclear</c>.</summary>
public sealed record ProposedVerdict(
    [property: JsonPropertyName("criterion")] string Criterion,
    [property: JsonPropertyName("verdict")] string Verdict,
    [property: JsonPropertyName("evidence_quote")] string? EvidenceQuote,
    [property: JsonPropertyName("text_quote")] string? TextQuote,
    [property: JsonPropertyName("missing")] string? Missing,
    [property: JsonPropertyName("why")] string Why);

/// <summary>A broken explicit instruction that is not in the rubric.</summary>
public sealed record ProposedExtraRequirement(
    [property: JsonPropertyName("requirement_quote")] string RequirementQuote,
    [property: JsonPropertyName("text_quote")] string? TextQuote,
    [property: JsonPropertyName("missing")] string? Missing,
    [property: JsonPropertyName("why")] string Why);

/// <summary>An important point of the material the text leaves out.</summary>
public sealed record ProposedCoverageGap(
    [property: JsonPropertyName("material_quote")] string MaterialQuote,
    [property: JsonPropertyName("problem")] string Problem);

/// <summary>
/// State of an earlier finding as its reviewer reports it; <see cref="Status"/> is <c>resolved</c> or <c>still_there</c>. The reader
/// review sends no <see cref="Missing"/>.
/// </summary>
public sealed record ProposedEarlierStatus(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("text_quote")] string? TextQuote,
    [property: JsonPropertyName("missing")] string? Missing = null);

/// <summary>Answer of the critical first reader; <see cref="WouldAct"/> is <c>yes</c>, <c>partly</c> or <c>no</c>.</summary>
public sealed record ReaderAnswer(
    [property: JsonPropertyName("would_act")] string WouldAct,
    [property: JsonPropertyName("first_reaction")] string FirstReaction,
    [property: JsonPropertyName("findings")] IReadOnlyList<ProposedReaderFinding> Findings,
    [property: JsonPropertyName("earlier")] IReadOnlyList<ProposedEarlierStatus> Earlier);

/// <summary>A problem the critical first reader reports.</summary>
public sealed record ProposedReaderFinding(
    [property: JsonPropertyName("kind")] string Kind,
    [property: JsonPropertyName("text_quote")] string TextQuote,
    [property: JsonPropertyName("text_quote_2")] string? TextQuote2,
    [property: JsonPropertyName("problem")] string Problem,
    [property: JsonPropertyName("suggestion")] string Suggestion,
    [property: JsonPropertyName("impact")] string Impact,
    [property: JsonPropertyName("criterion")] string? Criterion);

/// <summary>Answer of the iteration advisor.</summary>
public sealed record ProposedPlan(
    [property: JsonPropertyName("diagnosis")] string Diagnosis,
    [property: JsonPropertyName("changes")] IReadOnlyList<ProposedPlanChange> Changes,
    [property: JsonPropertyName("keep")] IReadOnlyList<string> Keep,
    [property: JsonPropertyName("discard")] IReadOnlyList<ProposedPlanDiscard> Discard,
    [property: JsonPropertyName("length")] string Length);

/// <summary>A change as the iteration advisor planned it.</summary>
public sealed record ProposedPlanChange(
    [property: JsonPropertyName("do")] string Do,
    [property: JsonPropertyName("where")] string? Where,
    [property: JsonPropertyName("because")] IReadOnlyList<string> Because,
    [property: JsonPropertyName("priority")] string Priority,
    [property: JsonPropertyName("kind")] string Kind);

/// <summary>A review point the iteration advisor drops.</summary>
public sealed record ProposedPlanDiscard(
    [property: JsonPropertyName("finding")] string Finding,
    [property: JsonPropertyName("reason_kind")] string ReasonKind,
    [property: JsonPropertyName("reason")] string Reason);
