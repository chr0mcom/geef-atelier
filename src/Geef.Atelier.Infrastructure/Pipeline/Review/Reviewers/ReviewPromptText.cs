using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Geef.Atelier.Core.Domain.Checks;
using Geef.Atelier.Core.Domain.Review;
using Geef.Atelier.Core.Domain.Writing;
using Geef.Atelier.Infrastructure.Llm;

namespace Geef.Atelier.Infrastructure.Pipeline.Review.Reviewers;

/// <summary>
/// The blocks the prompts of the review rounds share, the rule that defuses tag-like text in them, and the reading of their
/// structured answers. Every block ends with a line break; a block that does not apply is the empty string.
/// </summary>
internal static partial class ReviewPromptText
{
    [GeneratedRegex("<(/?)(material|request|answers_by_person|answers_by_assistant|about_the_person|files|file_map|source|text|problems"
        + "|change|checked_by_code|length|criteria|earlier_findings|changed_passages|earlier_text|reader|purpose|review_points"
        + "|last_revision|draft|original|edited|must_keep)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex TagStart();

    /// <summary>Replaces the angle bracket of tag-like text, so that content never opens or closes a block of a prompt.</summary>
    public static string Defuse(string text) => TagStart().Replace(text ?? string.Empty, "‹$1$2");

    /// <summary><paramref name="text"/> on one line, defused.</summary>
    public static string OneLine(string? text) =>
        Defuse(string.Join(' ', (text ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)));

    /// <summary>
    /// The block <c>&lt;checked_by_code&gt;</c>: the rules of the request that code checks exactly, with the band derived from a length
    /// the request gives in another way (<paramref name="derived"/>), when there is one.
    /// </summary>
    public static string CheckedByCode(OrderConstraints constraints, DerivedLength? derived = null)
    {
        var lines = new List<string>();
        if (constraints.Length is { } length)
            lines.Add($"- length: \"{OneLine(length.Quote)}\"");
        else if (derived is not null)
            lines.Add($"- length: \"{OneLine(derived.Quote)}\" ({OneLine(derived.Describe())})");
        if (constraints.Language is { } language)
            lines.Add($"- language: {DraftCheckEvaluator.LanguageName(language)}");
        if (constraints.ForbidPlaceholders)
            lines.Add(constraints.ForbidPlaceholdersQuote is { } quote ? $"- no placeholders: \"{OneLine(quote)}\"" : "- no placeholders");
        lines.AddRange(constraints.ForbiddenPatterns.Select(p => $"- no {PatternName(p.Pattern)}: \"{OneLine(p.Quote)}\""));
        lines.AddRange(constraints.RequiredTerms.Select(t => $"- must contain: \"{OneLine(t.Term)}\""));
        lines.AddRange(constraints.ForbiddenTerms.Select(t => $"- must not contain: \"{OneLine(t.Term)}\""));
        return lines.Count == 0
            ? "<checked_by_code>none</checked_by_code>\n"
            : "<checked_by_code>\n" + string.Join('\n', lines) + "\n</checked_by_code>\n";
    }

    /// <summary>
    /// The block <c>&lt;length&gt;</c>: the words of <paramref name="text"/> as code counts them and, when there is one, the length
    /// asked for. A rule read from the request goes before the derived band.
    /// </summary>
    public static string Length(string text, OrderConstraints constraints, DerivedLength? derived) =>
        "<length>" + LengthSentence(text, constraints, derived) + "</length>\n";

    /// <summary>The words of <paramref name="text"/> and the length asked for, as in <see cref="Length"/>, without the tags.</summary>
    public static string LengthSentence(string text, OrderConstraints constraints, DerivedLength? derived)
    {
        var block = new StringBuilder("The text has ")
            .Append(Number(DraftCheckEvaluator.CountWords(text))).Append(" words");
        var asked = constraints.Length ?? derived?.Band;
        if (asked is { Unit: LengthUnit.Characters })
            block.Append(" and ").Append(Number(DraftCheckEvaluator.CountCharacters(text))).Append(" characters");
        block.Append('.');
        if (asked is not null && Band(asked) is { } band)
        {
            block.Append(" Asked: \"").Append(OneLine(constraints.Length is null ? derived!.Quote : asked.Quote)).Append("\", taken as ")
                .Append(band).Append(asked.Unit == LengthUnit.Characters ? " characters" : " words");
            if (constraints.Length is null && !string.IsNullOrWhiteSpace(derived!.Assumption))
                block.Append(" (").Append(OneLine(derived.Assumption)).Append(')');
            block.Append('.');
        }
        return block.ToString();
    }

    /// <summary>The block <c>&lt;criteria&gt;</c>, each line marked as asked for or as expected of this kind of text.</summary>
    public static string Criteria(IReadOnlyList<ReviewCriterion> criteria)
    {
        if (criteria.Count == 0)
            return "<criteria>none</criteria>\n";
        var block = new StringBuilder("<criteria>\n");
        foreach (var criterion in criteria)
        {
            block.Append(criterion.Id).Append(criterion.Kind == CriterionKind.Explicit ? " [asked for] " : " [expected] ")
                .Append(OneLine(criterion.Requirement));
            if (criterion.Kind == CriterionKind.Explicit && !string.IsNullOrWhiteSpace(criterion.Quote))
                block.Append(" — \"").Append(OneLine(criterion.Quote)).Append('"');
            block.Append('\n');
        }
        return block.Append("</criteria>\n").ToString();
    }

    /// <summary>The block <c>&lt;earlier_findings&gt;</c>, or the empty string without earlier findings.</summary>
    public static string EarlierFindings(IReadOnlyList<ReviewFinding> earlier)
    {
        if (earlier.Count == 0)
            return string.Empty;
        var block = new StringBuilder("<earlier_findings>\n");
        foreach (var finding in earlier)
        {
            block.Append(finding.Id).Append(' ').Append(OneLine(finding.Problem));
            if (!string.IsNullOrWhiteSpace(finding.Excerpt))
                block.Append(" — \"").Append(OneLine(finding.Excerpt)).Append('"');
            if (!string.IsNullOrWhiteSpace(finding.Missing))
                block.Append(" / missing: ").Append(OneLine(finding.Missing));
            block.Append('\n');
        }
        return block.Append("</earlier_findings>\n").ToString();
    }

    /// <summary>
    /// The block <c>&lt;changed_passages&gt;</c> with the numbered paragraphs, or the empty string for <c>null</c> (no earlier
    /// text). An empty list means that passages were only removed.
    /// </summary>
    public static string ChangedPassages(IReadOnlyList<string>? passages)
    {
        if (passages is null)
            return string.Empty;
        if (passages.Count == 0)
            return "<changed_passages>none (passages were only removed)</changed_passages>\n";
        var block = new StringBuilder("<changed_passages>\n");
        for (var i = 0; i < passages.Count; i++)
            block.Append('[').Append(Number(i + 1)).Append("] ").Append(Defuse(passages[i])).Append('\n');
        return block.Append("</changed_passages>\n").ToString();
    }

    /// <summary>The paragraphs of <paramref name="text"/> that are not in <paramref name="baseText"/> (<see cref="ParagraphDiff"/>).</summary>
    public static IReadOnlyList<string> ChangedParagraphs(string baseText, string text) =>
        ParagraphDiff.Compute(Unified(baseText), Unified(text))
            .Where(c => c.Op == ParagraphDiff.Op.Insert).Select(c => c.Text).ToList();

    /// <summary>A structured-output tool from a schema given as text.</summary>
    public static LlmTool Tool(string name, string description, string schemaJson)
    {
        using var schema = JsonDocument.Parse(schemaJson);
        return new LlmTool { Name = name, Description = description, InputSchema = schema.RootElement.Clone() };
    }

    /// <summary><paramref name="json"/> as <typeparamref name="T"/>, or <c>null</c> when it does not have that shape.</summary>
    public static T? Read<T>(string json) where T : class
    {
        try
        {
            return JsonSerializer.Deserialize<T>(json);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>The entries of <paramref name="items"/> that are not <c>null</c>.</summary>
    public static IReadOnlyList<T> Present<T>(IReadOnlyList<T> items) where T : class => items.Where(i => i is not null).ToList();

    /// <summary>The entries about earlier findings without <c>null</c> entries or values.</summary>
    public static IReadOnlyList<ProposedEarlierStatus> Earlier(IReadOnlyList<ProposedEarlierStatus> earlier) =>
        Present(earlier).Select(e => e with { Id = e.Id ?? string.Empty, Status = e.Status ?? string.Empty }).ToList();

    private static string Unified(string text) => text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');

    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);

    private static string? Band(LengthConstraint length) => (length.Min, length.Max) switch
    {
        ({ } min, { } max) when min == max => length.Kind == LengthKind.About ? $"about {Number(min)}" : Number(min),
        ({ } min, { } max) => $"{Number(min)}–{Number(max)}",
        ({ } min, null) => $"at least {Number(min)}",
        (null, { } max) => $"at most {Number(max)}",
        _ => null,
    };

    private static string PatternName(ForbiddenPattern pattern) => pattern switch
    {
        ForbiddenPattern.Lists => "lists",
        ForbiddenPattern.Headings => "headings",
        ForbiddenPattern.Subheadings => "subheadings",
        _ => "emojis",
    };
}
