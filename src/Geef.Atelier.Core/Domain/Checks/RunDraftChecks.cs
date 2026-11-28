using System.Globalization;

namespace Geef.Atelier.Core.Domain.Checks;

/// <summary>The checks without an AI model as they count in a run, including the rule for runs that change an earlier version.</summary>
public static class RunDraftChecks
{
    /// <summary>
    /// Note on a rule of the first request the changed text does not keep: <c>{0}</c> is what the first request asked for (its words in
    /// quotes, or the language), <c>{1}</c> what the new version does instead.
    /// </summary>
    public const string FirstRequestNoteFormat =
        "Your first request asked for {0}; the new version does not keep to it: {1}. Please check whether your change meant this.";

    /// <summary>
    /// The checks of <paramref name="draft"/> (<see cref="DraftCheckEvaluator.Evaluate"/>). With <paramref name="revision"/> every rule
    /// read from the first request (<see cref="DraftCheckResultExtensions.IsFirstRequestRule"/>: length, language, no placeholders, forbidden forms, forbidden and
    /// required words) never blocks, because the change the person asked for may replace it; one the text misses carries
    /// <see cref="FirstRequestNoteFormat"/>. The checks that always apply (not empty, no remark before the text, the placeholders to fill
    /// in, the calculations) stay as they are.
    /// </summary>
    public static IReadOnlyList<DraftCheckResult> Evaluate(string draft, OrderConstraints constraints, bool revision)
    {
        var results = DraftCheckEvaluator.Evaluate(draft, constraints);
        if (!revision)
            return results;

        var forbidden = new Queue<TermRule>(constraints.ForbiddenTerms);
        var required = new Queue<TermRule>(constraints.RequiredTerms);
        var mapped = new List<DraftCheckResult>(results.Count);
        foreach (var result in results)
        {
            var rule = result.Code switch
            {
                DraftCheckCodes.ForbiddenTerm => forbidden.TryDequeue(out var f) ? f : null,
                DraftCheckCodes.RequiredTerm => required.TryDequeue(out var r) ? r : null,
                _ => null,
            };
            if (!result.IsFirstRequestRule() || result.Passed)
                mapped.Add(result);
            else
                mapped.Add(result with { Blocking = false, Message = FirstRequestNote(draft, constraints, result, rule) });
        }
        return mapped;
    }

    private static string FirstRequestNote(string draft, OrderConstraints constraints, DraftCheckResult result, TermRule? rule)
    {
        var asked = result.Code == DraftCheckCodes.Language && constraints.Language is { } language
            ? "a text in " + DraftCheckEvaluator.LanguageName(language)
            : $"\"{result.Quote ?? constraints.Length?.Quote ?? string.Empty}\"";
        var instead = result.Code switch
        {
            DraftCheckCodes.Length when constraints.Length is { } length => length.Unit == LengthUnit.Words
                ? $"it has {DraftCheckEvaluator.CountWords(draft).ToString("N0", CultureInfo.InvariantCulture)} words"
                : $"it has {DraftCheckEvaluator.CountCharacters(draft).ToString("N0", CultureInfo.InvariantCulture)} characters",
            DraftCheckCodes.Language => TextLanguageGuess.Guess(draft) is { } guessed ? "it is in " + DraftCheckEvaluator.LanguageName(guessed) : "it is in another language",
            DraftCheckCodes.Placeholders => "it has placeholders",
            DraftCheckCodes.Lists => "it uses lists",
            DraftCheckCodes.Headings => "it uses headings",
            DraftCheckCodes.Emojis => "it uses emojis",
            DraftCheckCodes.ForbiddenTerm => rule is null ? "it uses words that were ruled out" : $"it uses \"{rule.Term}\"",
            DraftCheckCodes.RequiredTerm => rule is null ? "it lacks words that were asked for" : $"it does not contain \"{rule.Term}\"",
            _ => "it does not pass this check",
        };
        return string.Format(CultureInfo.InvariantCulture, FirstRequestNoteFormat, asked, instead);
    }
}
