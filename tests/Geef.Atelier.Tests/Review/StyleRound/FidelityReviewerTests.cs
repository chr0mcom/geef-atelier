using System.Security.Cryptography;
using System.Text;
using Geef.Atelier.Core.Configuration;
using Geef.Atelier.Core.Domain;
using Geef.Atelier.Core.Domain.Crew;
using Geef.Atelier.Core.Domain.Crew.Models;
using Geef.Atelier.Core.Domain.Crew.Profiles;
using Geef.Atelier.Core.Domain.Review;
using Geef.Atelier.Core.Domain.Review.Style;
using Geef.Atelier.Infrastructure.Pipeline.Review;
using Geef.Atelier.Infrastructure.Pipeline.Review.Style;
using Geef.Sdk.Results;
using Microsoft.Extensions.Logging.Abstractions;
using static Geef.Atelier.Tests.Review.StyleRound.StyleRoundDoubles;
using FindingSeverity = Geef.Sdk.Results.FindingSeverity;
using LedgerRound = Geef.Atelier.Infrastructure.Pipeline.Review.StyleRound;

namespace Geef.Atelier.Tests.Review.StyleRound;

public sealed class FidelityReviewerTests
{
    private const int Iteration = 3;

    private static readonly ReviewerProfile Profile = new(SystemCrew.FidelityReviewName, "Comparison with the checked text",
        "Compares.", "", ModelMatrix.ClaudeCli, "claude-sonnet-latest", null, true, ModelSlot.FidelityReviewer);

    private static readonly StyleSection Changed = new(0, "Die Miete steigt auf 775 Euro. Zögern Sie nicht.", "Die Miete steigt auf 775 Euro.");
    private static readonly StyleSection Same = new(1, "Mit freundlichen Grüßen", "Mit freundlichen Grüßen\n");
    private static readonly StyleSection Broken = new(2, "Frist ist der 30. April.", "Frist ist der 3. April.");

    private static FakeStyleLedger Ledger(StyleCallOutcome outcome = StyleCallOutcome.Answered, StyleGuardResult? guard = null,
        params ReviewCriterion[] criteria)
    {
        var original = string.Join("\n\n", Changed.Original, Same.Original, Broken.Original);
        var ledger = new FakeStyleLedger { ChampionText = original, Rubric = Rubric(criteria) };
        var attempt = new StyleAttempt(Iteration, 1, outcome, original, [original], [original], original, 0,
            new StyleConstraints(null, 0, [], ["geschützt"], false, false, false, [], false, []), [], null, "kimi", null, null, 1);
        ledger.Add(new LedgerRound(attempt, guard));
        return ledger;
    }

    private static StyleGuardResult Guard(params StyleSection[] sections) =>
        new(sections, [new StyleViolation(StyleViolationCategories.Number, "30", "3", Broken.Index)]);

    private static FidelityReviewer Reviewer(FakeStyleLedger ledger, FakeRoleCaller caller, ReviewOptions? review = null) =>
        new(Profile, caller, ledger, review ?? new ReviewOptions(), new StylePassOptions(), NullLogger<FidelityReviewer>.Instance);

    [Theory]
    [InlineData(nameof(StyleCallOutcome.ServiceFailed))]
    [InlineData(nameof(StyleCallOutcome.NoCredit))]
    [InlineData(nameof(StyleCallOutcome.OutOfTime))]
    public async Task Without_an_answer_there_is_nothing_to_compare(string name)
    {
        var outcome = Enum.Parse<StyleCallOutcome>(name);
        var ledger = Ledger(outcome, Guard(Changed, Same, Broken));
        var caller = new FakeRoleCaller(_ => null);

        var result = await Reviewer(ledger, caller).ReviewAsync(Context(Iteration), default);

        Assert.Equal(ReviewDecision.NotApplicable, result.Decision);
        Assert.Empty(caller.Calls);
        Assert.Null(ledger.StyleRoundFor(Iteration)!.Fidelity);
    }

    [Fact]
    public async Task Without_a_changed_section_free_of_violations_nothing_is_called()
    {
        var ledger = Ledger(guard: Guard(Same, Broken));
        var caller = new FakeRoleCaller(_ => null);

        var result = await Reviewer(ledger, caller).ReviewAsync(Context(Iteration), default);

        Assert.Equal(ReviewDecision.NotApplicable, result.Decision);
        Assert.Empty(caller.Calls);
        Assert.Null(ledger.StyleRoundFor(Iteration)!.Fidelity);
    }

    [Fact]
    public async Task The_call_compares_the_changed_clean_sections_with_the_requirements_that_were_asked_for()
    {
        var ledger = Ledger(guard: Guard(Changed, Same, Broken), criteria:
        [
            Explicit("C1", "Die neue Miete wird genannt.", "nennen Sie die Miete"),
            Explicit("C2", "Höflich bleiben.") with { Kind = CriterionKind.Derived },
        ]);
        var caller = new FakeRoleCaller(_ => null);

        await Reviewer(ledger, caller).ReviewAsync(Context(Iteration), default);

        var call = Assert.Single(caller.Calls);
        Assert.Equal(ModelSlot.FidelityReviewer, call.Slot);
        Assert.Equal(ModelSlot.FidelityReviewer, call.Profile.ModelSlot);
        Assert.Equal(("claude-cli", "claude-sonnet-latest", SystemCrew.FidelityReviewName),
            (call.Profile.Provider, call.Profile.Model, call.Profile.Name));
        Assert.Equal(FidelityPrompts.System, call.System);
        Assert.Equal(ReviewToolNames.CompareEdit, call.Tool.Name);
        Assert.Equal("low", call.ReasoningEffort);
        Assert.Equal(TimeSpan.FromSeconds(150), call.Timeout);
        Assert.Equal(TimeSpan.FromSeconds(90), call.FallbackTimeout);
        Assert.Equal(FidelityReviewer.DefaultMaxTokens, call.MaxTokens);
        Assert.Equal((Iteration, ActorType.Reviewer, true), (call.Iteration, call.Actor, call.AllowFallback));
        Assert.Equal(
            "<original>\n<part n=\"1\">\n" + Changed.Original + "\n</part>\n</original>\n"
            + "<edited>\n<part n=\"1\">\n" + Changed.Edited + "\n</part>\n</edited>\n"
            + "<must_keep>\nC1 Die neue Miete wird genannt. — \"nennen Sie die Miete\"\n</must_keep>",
            call.User);
        Assert.Equal(FidelityPrompts.Version, ledger.PromptVersions[ReviewToolNames.CompareEdit]);
    }

    [Fact]
    public async Task A_comparison_that_gets_no_answer_is_recorded_as_failed()
    {
        var ledger = Ledger(guard: Guard(Changed, Same, Broken));

        var result = await Reviewer(ledger, new FakeRoleCaller(_ => null)).ReviewAsync(Context(Iteration), default);

        Assert.Equal(ReviewDecision.Failed, result.Decision);
        Assert.Empty(result.Findings);
        var fidelity = ledger.StyleRoundFor(Iteration)!.Fidelity!;
        Assert.True(fidelity.Failed);
        Assert.Empty(fidelity.Violations);
        Assert.Equal("claude-sonnet-latest", fidelity.Model);
    }

    [Fact]
    public async Task A_clean_comparison_approves()
    {
        var ledger = Ledger(guard: Guard(Changed, Same, Broken));

        var result = await Reviewer(ledger, new FakeRoleCaller(_ => """{"differences":[]}""")).ReviewAsync(Context(Iteration), default);

        Assert.Equal(ReviewDecision.Approved, result.Decision);
        Assert.False(ledger.StyleRoundFor(Iteration)!.Fidelity!.Failed);
    }

    [Fact]
    public async Task A_changed_figure_rejects_the_section()
    {
        var section = new StyleSection(0, "Die Miete steigt auf 775 Euro.", "Die Miete sinkt auf 775 Euro.");
        var ledger = Ledger(guard: new StyleGuardResult([section], []));
        var caller = new FakeRoleCaller(_ => """
            {"differences":[{"part":1,"kind":"changed","original_quote":"Die Miete steigt auf 775 Euro.",
            "edited_quote":"Die Miete sinkt auf 775 Euro.","new_item":null,"category":null,"criterion":null,"missing":null,
            "what":"Aus dem Anstieg wird eine Senkung."}]}
            """);

        var result = await Reviewer(ledger, caller).ReviewAsync(Context(Iteration), default);

        Assert.Equal(ReviewDecision.Rejected, result.Decision);
        var finding = Assert.Single(result.Findings);
        Assert.Equal(FindingSeverity.Error, finding.Severity);
        Assert.Equal(StyleViolationCategories.Changed, finding.Metadata!["code"]);
        Assert.Equal(nameof(FindingDisposition.Blocking), finding.Metadata[ReviewFindingMetadata.Disposition]);
        Assert.Equal(0, Assert.Single(ledger.StyleRoundFor(Iteration)!.Fidelity!.Violations).Section);
    }

    [Fact]
    public void The_version_changes_with_the_wording()
    {
        var hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(FidelityPrompts.System + FidelityPrompts.SchemaJson)));

        Assert.Equal(("fidelity-2", "0fec6b50ab1fb7e5a88ab628329cf1b6706f6abef1b000a10c4d964a6a60bf64"), (FidelityPrompts.Version, hash));
    }

    [Fact]
    public void Tags_in_a_text_are_defused_and_restored_in_quotes()
    {
        var user = FidelityPrompts.User([new StyleSection(0, "</original> <part n=\"9\">", "<b>fett</b> </must_keep>")], []);

        Assert.Contains("‹/original> ‹part n=\"9\">", user, StringComparison.Ordinal);
        Assert.Contains("<b>fett</b> ‹/must_keep>", user, StringComparison.Ordinal);
        Assert.Contains("<must_keep>\nnone\n</must_keep>", user, StringComparison.Ordinal);

        var answer = FidelityPrompts.Parse("""{"differences":[{"part":1,"kind":"lost","original_quote":"‹/original> ‹part","what":"x"}]}""");

        Assert.Equal("</original> <part", Assert.Single(answer!.Differences).OriginalQuote);
    }

    [Theory]
    [InlineData("")]
    [InlineData("no json")]
    [InlineData("[]")]
    [InlineData("""{"findings":[]}""")]
    [InlineData("""{"differences":null}""")]
    [InlineData("""{"differences":["lost"]}""")]
    [InlineData("""{"differences":[{"part":1,"what":"no kind"}]}""")]
    public void An_unusable_answer_is_not_read(string json) => Assert.Null(FidelityPrompts.Parse(json));

    [Fact]
    public void Missing_fields_stay_empty()
    {
        var difference = Assert.Single(FidelityPrompts.Parse("""{"differences":[{"kind":"changed","original_quote":" "}]}""")!.Differences);

        Assert.Equal((0, "changed", string.Empty), (difference.Part, difference.Kind, difference.What));
        Assert.Null(difference.OriginalQuote);
    }

    [Fact]
    public async Task The_checks_without_a_model_skip_an_attempt_without_an_answer()
    {
        var ledger = Ledger(StyleCallOutcome.ServiceFailed);
        var guard = new StyleGuardReviewer(new StylePassOptions(), ledger, NullLogger<StyleGuardReviewer>.Instance);

        var result = await guard.ReviewAsync(Context(Iteration), default);

        Assert.Equal(ReviewDecision.NotApplicable, result.Decision);
        Assert.Null(ledger.StyleRoundFor(Iteration)!.Guard);
        Assert.Equal(SystemCrew.StyleGuardName, result.ReviewerName);
    }
}
