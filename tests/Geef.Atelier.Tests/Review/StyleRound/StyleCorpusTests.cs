using Geef.Atelier.Core.Configuration;
using Geef.Atelier.Core.Domain.Review.Style;
using Geef.Atelier.Infrastructure.Pipeline.Review;
using Geef.Atelier.Infrastructure.Pipeline.Review.Style;
using Geef.Sdk.Results;
using Microsoft.Extensions.Logging.Abstractions;
using static Geef.Atelier.Tests.Review.StyleRound.StyleRoundDoubles;

namespace Geef.Atelier.Tests.Review.StyleRound;

/// <summary>
/// The editor and the checks without a model on the real answers of Kimi from the preliminary study (invented texts). The answers
/// were read as clean edits: no check may reject one of them. That includes "6 Jahre" becoming "sechs Jahren", the short quoted
/// phrases that were dropped, the dropped inline command that a code block still holds, and a text cut to 35 percent of its words
/// without losing information. Needs the rules of the envelope, the splitter and the guard.
/// </summary>
public sealed class StyleCorpusTests
{
    public static TheoryData<string> Answers()
    {
        var data = new TheoryData<string>();
        foreach (var name in StyleCorpus.Names())
            data.Add(name);
        return data;
    }

    [Fact]
    public void The_corpus_holds_24_answers_and_every_input_is_found()
    {
        var names = StyleCorpus.Names().ToList();

        Assert.Equal(24, names.Count);
        foreach (var name in names)
        {
            var (input, raw, edited) = StyleCorpus.Load(name);
            Assert.False(string.IsNullOrWhiteSpace(input));
            Assert.StartsWith("Einordnung:", raw, StringComparison.Ordinal);
            Assert.False(string.IsNullOrWhiteSpace(edited));
        }
    }

    [Theory]
    [MemberData(nameof(Answers))]
    public async Task A_real_answer_is_read_and_passes_the_checks(string name)
    {
        var (input, raw, expected) = StyleCorpus.Load(name);
        var ledger = new FakeStyleLedger { ChampionText = input };
        var client = new ScriptedStyleClient((_, _) => Answer(raw));
        var editorInput = Input();

        var attempt = await Editor(ledger, client).EditAsync(editorInput, default);

        Assert.Equal(StyleCallOutcome.Answered, attempt.Outcome);
        Assert.Equal(expected.Trim(), attempt.Edited!.Trim());

        var asInTheStudy = new FakeStyleLedger { ChampionText = input };
        asInTheStudy.RecordStyleAttempt(attempt with { Constraints = attempt.Constraints with { NotGerman = false } });
        var guard = new StyleGuardReviewer(new StylePassOptions(), asInTheStudy, NullLogger<StyleGuardReviewer>.Instance);

        var result = await guard.ReviewAsync(Context(editorInput.Iteration), default);

        var found = asInTheStudy.StyleRoundFor(editorInput.Iteration)!.Guard!.Violations;
        Assert.True(found.Count == 0, string.Join(Environment.NewLine, found.Select(v => $"{v.Category} [{v.Section}] '{v.Original}' -> '{v.Found}'")));
        Assert.Equal(ReviewDecision.Approved, result.Decision);
    }
}
