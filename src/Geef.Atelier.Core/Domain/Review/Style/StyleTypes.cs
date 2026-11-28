using System.Text.Json.Serialization;
using Geef.Atelier.Core.Domain.Checks;

namespace Geef.Atelier.Core.Domain.Review.Style;

/// <summary>
/// The conditions of one style edit. <see cref="CurrentCount"/> is the length of the text in the unit of <see cref="Length"/>,
/// <see cref="KeepOrDrop"/> the passages that stay word for word or go entirely (open fact findings), <see cref="NewPassages"/> the
/// passages that are new since an already edited earlier version, <see cref="Excerpt"/> marks a piece of a split text,
/// <see cref="RetryLines"/> the finished condition lines of a second attempt.
/// </summary>
public sealed record StyleConstraints(LengthConstraint? Length, int CurrentCount, IReadOnlyList<string> RequiredTerms,
    IReadOnlyList<string> KeepOrDrop, bool StructureFixed, bool NotGerman, bool AlreadyEdited,
    IReadOnlyList<string> NewPassages, bool Excerpt, IReadOnlyList<string> RetryLines);

/// <summary>Kinds of condition lines, counted per run (<see cref="Reports.ReportStyle.Auflagen"/>).</summary>
public static class StyleAuflagenKinds
{
    /// <summary>The length line.</summary>
    public const string Length = "length";

    /// <summary>The required words.</summary>
    public const string RequiredTerms = "required_terms";

    /// <summary>The passages that stay word for word or go.</summary>
    public const string KeepOrDrop = "keep_or_drop";

    /// <summary>Headings stay.</summary>
    public const string Headings = "headings";

    /// <summary>The text is not German.</summary>
    public const string NotGerman = "not_german";

    /// <summary>The text was already edited.</summary>
    public const string AlreadyEdited = "already_edited";

    /// <summary>The text is a piece of a longer one.</summary>
    public const string Excerpt = "excerpt";

    /// <summary>The lines of a second attempt.</summary>
    public const string Retry = "retry";
}

/// <summary>Categories of <see cref="StyleViolation.Category"/>.</summary>
public static class StyleViolationCategories
{
    /// <summary>Numbers differ.</summary>
    public const string Number = "number";

    /// <summary>Month or weekday names differ.</summary>
    public const string DateWord = "date_word";

    /// <summary>Links differ.</summary>
    public const string Link = "link";

    /// <summary>E-mail addresses differ.</summary>
    public const string Email = "email";

    /// <summary>Placeholders differ.</summary>
    public const string Placeholder = "placeholder";

    /// <summary>Code differs.</summary>
    public const string Code = "code";

    /// <summary>A quotation is gone or changed.</summary>
    public const string Quotation = "quotation";

    /// <summary>Headings differ although they are fixed.</summary>
    public const string Heading = "heading";

    /// <summary>A protected passage was reworded.</summary>
    public const string KeepVerbatim = "keep_verbatim";

    /// <summary>A required word is gone.</summary>
    public const string RequiredTerm = "required_term";

    /// <summary>The language changed.</summary>
    public const string Language = "language";

    /// <summary>Typography of a text that is not German changed.</summary>
    public const string Typography = "typography";

    /// <summary>Too much was cut.</summary>
    public const string Shrink = "shrink";

    /// <summary>The section grew too much.</summary>
    public const string Growth = "growth";

    /// <summary>Marks of the request or prompt remains.</summary>
    public const string Envelope = "envelope";

    /// <summary>A check the best version passed no longer passes.</summary>
    public const string CheckRegression = "check_regression";

    /// <summary>The comparison: something says something else.</summary>
    public const string Changed = "changed";

    /// <summary>The comparison: something new was stated.</summary>
    public const string Added = "added";

    /// <summary>The comparison: something was lost.</summary>
    public const string Lost = "lost";

    /// <summary>The comparison: something the person asked for is no longer done.</summary>
    public const string RequirementBroken = "requirement_broken";

    /// <summary>A check of the section could not be carried out, so the section is not used.</summary>
    public const string Unchecked = "unchecked";
}

/// <summary>Reasons of a style edit that was not applied (<see cref="StyleDecision.Reason"/>).</summary>
public static class StylePassReasons
{
    /// <summary>Switched off by configuration.</summary>
    public const string SwitchedOff = "switched_off";

    /// <summary>Not set up (no key).</summary>
    public const string NotConfigured = "not_configured";

    /// <summary>The service has no credit.</summary>
    public const string Credit = "credit";

    /// <summary>The service gave no usable answer.</summary>
    public const string Service = "service";

    /// <summary>No time was left.</summary>
    public const string Time = "time";

    /// <summary>The answer changed what the text says.</summary>
    public const string Rejected = "rejected";

    /// <summary>The answer could not be compared.</summary>
    public const string Unverified = "unverified";
}

/// <summary>A violation of a style edit; <see cref="Section"/> <see cref="WholeText"/> means the whole text.</summary>
public sealed record StyleViolation(string Category, string? Original, string? Found, int Section)
{
    /// <summary>Value of <see cref="Section"/> for a violation of the whole text.</summary>
    public const int WholeText = -1;
}

/// <summary>The answer of the style editor model after parsing.</summary>
public sealed record StyleAnswer(bool Parseable, string? Classification, string? Text);

/// <summary>A section of the original and what the style edit made of it; <see cref="Index"/> counts the sections of the text from 0.</summary>
public sealed record StyleSection(int Index, string Original, string Edited)
{
    /// <summary>
    /// All sections of the same edit, set by <see cref="StyleSplitter.Sections"/>, so that the checks see what another section keeps;
    /// <c>null</c> for a section looked at on its own.
    /// </summary>
    internal StyleDocument? Document { get; init; }
}

/// <summary>A difference the fidelity comparison reports.</summary>
public sealed record FidelityDifference(
    [property: JsonPropertyName("part")] int Part,
    [property: JsonPropertyName("kind")] string Kind,
    [property: JsonPropertyName("original_quote")] string? OriginalQuote,
    [property: JsonPropertyName("edited_quote")] string? EditedQuote,
    [property: JsonPropertyName("new_item")] string? NewItem,
    [property: JsonPropertyName("category")] string? Category,
    [property: JsonPropertyName("criterion")] string? Criterion,
    [property: JsonPropertyName("missing")] string? Missing,
    [property: JsonPropertyName("what")] string What);

/// <summary>Answer of the fidelity comparison.</summary>
public sealed record FidelityAnswer([property: JsonPropertyName("differences")] IReadOnlyList<FidelityDifference> Differences);

/// <summary>
/// The state of a style round, as the outcome rule sees it. <see cref="Attempt"/> is 1 or 2, <see cref="TimeLeft"/> says that a
/// second attempt still fits, <see cref="NoCredit"/> that the service answered HTTP 402.
/// </summary>
public sealed record StyleRoundState(int Attempt, bool ServiceFailed, bool Unchanged, bool FidelityFailed,
    int Sections, int SectionsReverted, double RevertedWordShare, bool WholeTextViolation, bool TimeLeft, bool NoCredit = false);

/// <summary>
/// What follows from a style round: either a final state (<see cref="Reason"/> is one of <see cref="StylePassReasons"/> for
/// <see cref="StylePassState.NotApplied"/>) or <see cref="Retry"/> with no final state.
/// </summary>
public sealed record StyleDecision(StylePassState? Final, string? Reason, bool Retry);
