using System.Text.Json;
using System.Text.RegularExpressions;
using Geef.Atelier.Core.Domain.Review;

namespace Geef.Atelier.Tests.EndToEnd.Fakes;

/// <summary>
/// The default answers of the path with review rounds, built from the request so that every quote can be found where the code looks
/// for it. Together they make the default run: a rubric with two explicit criteria quoted from the request, version 1 with the
/// second criterion violated, a plan with one change, a revision that adds one sentence, a re-check that says resolved, a style
/// edit that shortens two sentences and a fidelity comparison without findings. The decision of the requirements review depends on
/// the content (is the added sentence there, are there earlier findings), never on a call count, so several runs in one host and
/// repeated calls behave alike.
/// </summary>
internal static partial class ScriptedReviewDefaults
{
    /// <summary>
    /// The first version of the writer on the path with review rounds, as long as <see cref="ScriptedLlmEndpoint.ExecutorText"/> is
    /// not changed. Its second and third sentence carry the filler the default style edit removes.
    /// </summary>
    public const string ReviewedDraft =
        "The harbour museum welcomes visitors every weekend morning. It should be noted that the guided tour begins at the old lighthouse gate. " +
        "Needless to say, our volunteers are very happy to answer your questions. Tickets are sold at the small desk next to the entrance.";

    /// <summary>The sentence the default revision adds; the default requirements review takes it as the proof of a resolved point.</summary>
    public const string RevisionSentence = "The text now also covers the closing point of the request.";

    /// <summary>The criterion every run that changes an earlier version carries.</summary>
    public const string KeepTheRestRequirement = "Everything the change does not ask for stays as it is.";

    /// <summary>The default fidelity comparison: no difference.</summary>
    public const string FidelityJson = """{"differences":[]}""";

    private const string FirstDraftMarker = "A copy edit follows that removes filler and stock phrases";
    private const string RevisionMarker = "an editor decided what to change";
    private const string RepairMarker = "It fixed some things and broke others.";
    private const string NotesMarker = "<!-- atelier-notes";

    private static readonly string[] RevisionSentences =
    [
        RevisionSentence,
        "A further revision added this closing remark.",
        "Another revision added this final remark.",
        "The latest revision added this last remark.",
    ];

    private static readonly string[] FillerOpeners =
        ["It should be noted that ", "Needless to say, ", "It is worth mentioning that ", "As a matter of fact, "];

    /// <summary>
    /// The writer: a revision or repair of the path with review rounds is the base text plus one new sentence; its first version is
    /// <see cref="ReviewedDraft"/> while <paramref name="executorText"/> is the default; every other call gets
    /// <paramref name="executorText"/>.
    /// </summary>
    public static string Writer(RecordedLlmCall call, string executorText)
    {
        var prompt = call.UserPrompt;
        if (prompt.Contains(RevisionMarker, StringComparison.Ordinal) || prompt.Contains(RepairMarker, StringComparison.Ordinal))
            return Revise(BaseText(call));
        return executorText == ScriptedLlmEndpoint.DefaultExecutorText && prompt.Contains(FirstDraftMarker, StringComparison.Ordinal)
            ? ReviewedDraft
            : executorText;
    }

    /// <summary>
    /// A rubric with two explicit criteria quoted from the first and the last words of the request; for a change of an earlier
    /// version both quote the change and the second one is <see cref="KeepTheRestRequirement"/>.
    /// </summary>
    public static string Rubric(string prompt)
    {
        var change = Block(prompt, "change");
        var source = change ?? Block(prompt, "request") ?? prompt;
        var lines = source.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0 && !l.StartsWith('<')).ToList();
        if (lines.Count == 0)
            lines = [source.Trim()];
        var plain = lines.Where(l => !l.Any(char.IsDigit)).ToList();
        var candidates = plain.Count > 0 ? plain : lines;
        var first = Words(candidates[0], fromEnd: false);
        var second = change is null ? Words(candidates[^1], fromEnd: true) : first;

        return JsonSerializer.Serialize(new ProposedRubric(
            "Short information text", "Informationstext", "The person the request names.", "The reader can act on what the request is about.",
            [
                new ProposedCriterion("explicit", change is null ? "The text does what the opening words of the request ask for." : "The change the person asked for is made.", first),
                new ProposedCriterion("explicit", change is null ? "The text also covers what the closing words of the request ask for." : KeepTheRestRequirement, second),
            ],
            StructureFixed: false, LengthHint: null,
            Risks: ["The reader does not learn what the request is about."],
            Advice: ["Say the main point first."]));
    }

    /// <summary>
    /// Every listed criterion is met with a sentence of the text as evidence. As long as the prompt has no earlier findings and the
    /// text lacks <see cref="RevisionSentence"/>, one criterion is violated (the second explicit one; the first when the second is
    /// <see cref="KeepTheRestRequirement"/>). Every earlier finding is resolved.
    /// </summary>
    public static string Requirements(string prompt)
    {
        var text = LastBlock(prompt, "text") ?? string.Empty;
        var earlier = EarlierIds(prompt);
        var listed = Block(prompt, "criteria") ?? string.Empty;
        var criteria = CriterionLine().Matches(listed).Select(m => (Id: m.Groups[1].Value, Line: m.Value)).ToList();

        string? violated = null;
        if (earlier.Count == 0 && !text.Contains(RevisionSentence, StringComparison.Ordinal) && criteria.Count > 0)
        {
            var asked = criteria.Where(c => c.Line.Contains("[asked for]", StringComparison.Ordinal)).ToList();
            var pool = asked.Count > 0 ? asked : criteria;
            violated = pool.Count > 1 && !pool[1].Line.Contains(KeepTheRestRequirement, StringComparison.Ordinal) ? pool[1].Id : pool[0].Id;
        }

        var evidence = EvidenceSentence(text);
        var verdicts = criteria.Select(c => c.Id == violated
            ? new ProposedVerdict(c.Id, "violated", null, null,
                "The point the request ends with is not covered; it belongs at the end of the text.", "The text stops before it gets there.")
            : new ProposedVerdict(c.Id, "met", evidence, null, null, "The quoted passage does it.")).ToList();

        return JsonSerializer.Serialize(new RequirementsAnswer(verdicts, [], [],
            earlier.Select(id => new ProposedEarlierStatus(id, "resolved", null)).ToList()));
    }

    /// <summary>The first reader finds no problem; every earlier finding is resolved.</summary>
    public static string Reader(string prompt) =>
        JsonSerializer.Serialize(new ReaderAnswer("yes", "This is clear to me. I know what to do.", [],
            EarlierIds(prompt).Select(id => new ProposedEarlierStatus(id, "resolved", null)).ToList()));

    /// <summary>A plan with one change that answers every blocking point and note.</summary>
    public static string Plan(string prompt)
    {
        var points = ReviewPoint().Matches(Block(prompt, "review_points") ?? string.Empty)
            .Select(m => (Id: m.Groups[1].Value, Kind: m.Groups[2].Value)).ToList();
        var open = points.Where(p => p.Kind != "fixed").Select(p => p.Id).ToList();

        return JsonSerializer.Serialize(new ProposedPlan(
            "One point of the request is missing.",
            [new ProposedPlanChange("Add the missing point of the request in one sentence at the end of the text.", null,
                open.Count > 0 ? open : points.Select(p => p.Id).ToList(), "must", PlanChangeKinds.Change)],
            [], [], PlanLengths.Same));
    }

    /// <summary>The style edit of the text in the prompt: <see cref="Shorten"/> in the answer format of the style editor.</summary>
    public static string Style(string prompt) => StyleResponse(Shorten(LastBlock(prompt, "text") ?? string.Empty));

    /// <summary>A readable answer of the style editor that returns <paramref name="editedText"/>.</summary>
    public static string StyleResponse(string editedText) =>
        "Einordnung: Informationstext | Zielgruppe: Leserinnen und Leser | Ton: sachlich | Eingriff: mittel, Floskeln gestrichen\n---\n" + editedText;

    /// <summary>
    /// <paramref name="text"/> without filler openers and filler adverbs; when that shortens fewer than two sentences, further
    /// sentences lose one article. Headings, quotes, tables, code, links, quoted passages and the sentences a revision added stay
    /// as they are, and no number, name or date is touched.
    /// </summary>
    public static string Shorten(string text)
    {
        var lines = text.Split('\n');
        var fenced = false;
        var parts = new List<string[]>(lines.Length);
        var editable = new List<(int Line, int Part)>();
        for (var l = 0; l < lines.Length; l++)
        {
            var trimmed = lines[l].TrimStart();
            var fence = trimmed.StartsWith("```", StringComparison.Ordinal);
            parts.Add(SentenceBreak().Split(lines[l]));
            if (!fenced && !fence && trimmed.Length > 0 && trimmed[0] is not ('#' or '>' or '|' or '<'))
                for (var p = 0; p < parts[l].Length; p += 2)
                    if (IsEditable(parts[l][p]))
                        editable.Add((l, p));
            fenced ^= fence;
        }

        var shortened = new HashSet<(int, int)>();
        foreach (var (line, part) in editable)
        {
            var sentence = parts[line][part];
            foreach (var opener in FillerOpeners)
            {
                var at = sentence.IndexOf(opener, StringComparison.Ordinal);
                if (at < 0 || at + opener.Length >= sentence.Length)
                    continue;
                var rest = sentence[(at + opener.Length)..];
                sentence = sentence[..at] + char.ToUpperInvariant(rest[0]) + rest[1..];
            }
            sentence = FillerAdverb().Replace(sentence, string.Empty);
            if (sentence != parts[line][part])
            {
                parts[line][part] = sentence;
                shortened.Add((line, part));
            }
        }

        foreach (var (line, part) in editable)
        {
            if (shortened.Count >= 2)
                break;
            if (shortened.Contains((line, part)) || !Article().IsMatch(parts[line][part]))
                continue;
            parts[line][part] = Article().Replace(parts[line][part], " ", 1);
            shortened.Add((line, part));
        }

        return string.Join('\n', parts.Select(p => string.Concat(p)));
    }

    private static bool IsEditable(string sentence) =>
        sentence.IndexOfAny(['"', '“', '„', '«', '`']) < 0
        && !sentence.Contains("](", StringComparison.Ordinal)
        && !sentence.Contains("://", StringComparison.Ordinal)
        && !RevisionSentences.Any(s => sentence.Contains(s, StringComparison.Ordinal));

    private static string Revise(string baseText)
    {
        var notes = baseText.IndexOf(NotesMarker, StringComparison.Ordinal);
        var text = (notes < 0 ? baseText : baseText[..notes]).TrimEnd();
        var added = RevisionSentences.FirstOrDefault(s => !text.Contains(s, StringComparison.Ordinal)) ?? RevisionSentences[^1];
        var revised = text + "\n\n" + added;
        return notes < 0 ? revised : revised + "\n\n" + baseText[notes..];
    }

    private static string BaseText(RecordedLlmCall call)
    {
        if (call.DocumentMode && !string.IsNullOrWhiteSpace(call.Document))
            return call.Document;
        var prompt = call.UserPrompt;
        const string open = "<<<TEXT\n";
        var start = prompt.IndexOf(open, StringComparison.Ordinal);
        var end = start < 0 ? -1 : prompt.IndexOf("\nTEXT>>>", start, StringComparison.Ordinal);
        return end < 0 ? ReviewedDraft : prompt[(start + open.Length)..end];
    }

    private static string? EvidenceSentence(string text)
    {
        if (text.Contains(RevisionSentence, StringComparison.Ordinal))
            return RevisionSentence;
        var sentences = text.Split('\n')
            .Where(l => l.TrimStart() is { Length: > 0 } t && t[0] is not ('#' or '|' or '`' or '<'))
            .SelectMany(l => SentenceBreak().Split(l.Trim()))
            .Select(s => s.Trim())
            .Where(s => s.Length > 0)
            .ToList();
        var stable = Shorten(text);
        return sentences.FirstOrDefault(s => s.Length >= 12 && s.Count(c => c == ' ') >= 2 && stable.Contains(s, StringComparison.Ordinal))
               ?? sentences.FirstOrDefault();
    }

    private static string Words(string line, bool fromEnd)
    {
        const int count = 6;
        var words = Word().Matches(line);
        if (words.Count <= count)
            return line;
        return fromEnd
            ? line[words[words.Count - count].Index..]
            : line[..(words[count - 1].Index + words[count - 1].Length)];
    }

    private static List<string> EarlierIds(string prompt) =>
        EarlierLine().Matches(Block(prompt, "earlier_findings") ?? string.Empty).Select(m => m.Groups[1].Value).Distinct().ToList();

    private static string? Block(string prompt, string tag) => Between(prompt, tag, prompt.IndexOf($"<{tag}>", StringComparison.Ordinal));

    private static string? LastBlock(string prompt, string tag) => Between(prompt, tag, prompt.LastIndexOf($"<{tag}>", StringComparison.Ordinal));

    private static string? Between(string prompt, string tag, int open)
    {
        if (open < 0)
            return null;
        var start = open + tag.Length + 2;
        var end = prompt.IndexOf($"</{tag}>", start, StringComparison.Ordinal);
        return end < 0 ? null : prompt[start..end].Trim('\r', '\n');
    }

    [GeneratedRegex(@"^\s*(C\d+)\b.*$", RegexOptions.Multiline)]
    private static partial Regex CriterionLine();

    [GeneratedRegex(@"^\s*(F\d+)\b", RegexOptions.Multiline)]
    private static partial Regex EarlierLine();

    [GeneratedRegex(@"^\s*(F\d+)\s*\[(blocking|note|fixed)\]", RegexOptions.Multiline)]
    private static partial Regex ReviewPoint();

    [GeneratedRegex(@"((?<=[.!?])[ \t]+)")]
    private static partial Regex SentenceBreak();

    [GeneratedRegex(@"\b(?:very|really|actually|simply|wirklich|sehr|eigentlich) ")]
    private static partial Regex FillerAdverb();

    [GeneratedRegex(" the ")]
    private static partial Regex Article();

    [GeneratedRegex(@"\S+")]
    private static partial Regex Word();
}
