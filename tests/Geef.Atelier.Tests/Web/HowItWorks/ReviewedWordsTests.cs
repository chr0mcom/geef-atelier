using System.Text.RegularExpressions;
using Bunit;
using Bunit.TestDoubles;
using Geef.Atelier.Application.Orders;
using Geef.Atelier.Core.Configuration;
using Geef.Atelier.Web.Components.Pages;
using Geef.Atelier.Web.Components.Pages.Public;
using HowItWorksPage = Geef.Atelier.Web.Components.Pages.HowItWorks;
using Microsoft.Extensions.DependencyInjection;

namespace Geef.Atelier.Tests.Web.HowItWorks;

/// <summary>
/// With review rounds switched on, the start page, "How it works" and "Host it yourself" say what really happens (the plan, several
/// checks, improving and checking again, the final style edit and what is said when it is missing) in plain words: no technical
/// words on any of them, and on the start page nothing about rounds, being verified or fact-checked, vendors or model names.
/// </summary>
public sealed class ReviewedWordsTests : TestContext
{
    private static readonly string[] NeverOnAnyPage =
        ["crew", "run", "briefing", "grounding", "iteration", "convergence", "finalizer", "manuscript"];

    private static readonly string[] NeverOnTheStartPage =
    [
        "round", "rounds", "verified", "fact-checked", "Kimi", "OpenRouter", "Moonshot", "Claude Sonnet", "Sonnet", "Opus", "GPT",
        "Codex", "Gemini", "Anthropic", "OpenAI", "model", "models",
    ];

    private void Switch(ReviewMode review, StylePassMode style)
    {
        this.AddTestAuthorization().SetNotAuthorized();
        LandingSwitchesTests.UseShippedSettings(Services);
        Services.Configure<ReviewOptions>(o => o.Mode = review);
        Services.Configure<StylePassOptions>(o => o.Mode = style);
    }

    private static void AssertWithout(string text, IEnumerable<string> words)
    {
        foreach (var word in words)
            Assert.DoesNotMatch(new Regex($@"(?<![\w-]){Regex.Escape(word)}s?(?![\w-])", RegexOptions.IgnoreCase), text);
    }

    [Theory]
    [InlineData(ReviewMode.On, StylePassMode.On)]
    [InlineData(ReviewMode.On, StylePassMode.Off)]
    [InlineData(ReviewMode.Off, StylePassMode.On)]
    public void The_start_page_keeps_its_word_rules_and_offers_only_what_is_switched_on(ReviewMode review, StylePassMode style)
    {
        Switch(review, style);

        var cut = RenderComponent<Landing>();
        var text = cut.Find(".landing").TextContent;

        AssertWithout(text, NeverOnAnyPage.Concat(NeverOnTheStartPage));
        Assert.DoesNotContain("fixed once", text, StringComparison.OrdinalIgnoreCase);
        var styled = review == ReviewMode.On && style == StylePassMode.On;
        Assert.Equal(styled ? 1 : 0, cut.FindAll("[data-testid='landing-step-polish']").Count);
        Assert.Equal(styled ? 1 : 0, cut.FindAll("[data-testid='landing-privacy-style']").Count);
        Assert.Equal(styled ? 1 : 0, cut.FindAll("[data-testid='landing-example-style']").Count);
        Assert.Equal(review == ReviewMode.On ? 1 : 0, cut.FindAll("[data-testid='landing-step-checks']").Count);
        Assert.Contains(OrderTimeLines.Explained(review == ReviewMode.On), cut.Find("[data-testid='landing-time']").TextContent, StringComparison.Ordinal);
        if (review == ReviewMode.On)
        {
            Assert.DoesNotContain("one more try, at most", text, StringComparison.Ordinal);
            Assert.Equal(styled ? "Six steps from your words to your text." : "Five steps from your words to your text.",
                cut.Find("#lp-steps-title").TextContent);
        }
    }

    [Theory]
    [InlineData(ReviewMode.On, StylePassMode.On)]
    [InlineData(ReviewMode.On, StylePassMode.Off)]
    [InlineData(ReviewMode.Off, StylePassMode.On)]
    public void How_it_works_follows_both_switches_in_plain_words(ReviewMode review, StylePassMode style)
    {
        Switch(review, style);

        var cut = RenderComponent<HowItWorksPage>();
        var text = cut.Find("[data-testid='how-it-works']").TextContent;

        AssertWithout(text, NeverOnAnyPage);
        Assert.DoesNotContain("fixed once", text, StringComparison.OrdinalIgnoreCase);
        var reviewed = review == ReviewMode.On;
        var styled = reviewed && style == StylePassMode.On;
        Assert.Equal(reviewed ? "true" : "false", cut.Find("[data-testid='hiw-status-reviewed']").GetAttribute("data-on"));
        Assert.Equal(styled ? "true" : "false", cut.Find("[data-testid='hiw-status-styleedit']").GetAttribute("data-on"));
        string[] expected = reviewed
            ? ["ask", "questions", "plan", "write", "check", "improve", styled ? "polish" : "no-polish", "result"]
            : ["ask", "questions", "write", "check", "result"];
        var steps = cut.FindAll("[data-testid='hiw-step']");
        Assert.Equal(expected, steps.Select(s => s.GetAttribute("data-step")));
        Assert.Equal(Enumerable.Range(1, expected.Length).Select(n => n.ToString()), steps.Select(s => s.QuerySelector(".hiw-step-mark")!.TextContent));
        Assert.Contains(OrderTimeLines.Explained(reviewed), cut.Find("[data-testid='hiw-step-time']").TextContent, StringComparison.Ordinal);
        Assert.Equal(styled ? 1 : 0, cut.FindAll("[data-testid='hiw-checks-style']").Count);
        Assert.Equal(styled ? 1 : 0, cut.FindAll("[data-testid='hiw-privacy-style']").Count);
        if (reviewed)
        {
            Assert.DoesNotContain("the writer gets one more try", cut.Find("[data-testid='hiw-steps']").TextContent, StringComparison.Ordinal);
            Assert.DoesNotContain("It does not change the text.", cut.Find("[data-testid='hiw-step-factcheck']").TextContent, StringComparison.Ordinal);
            Assert.Contains("at most 4 drafts in all", cut.Find("[data-testid='hiw-step-improve']").TextContent, StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData(ReviewMode.On)]
    [InlineData(ReviewMode.Off)]
    public void Host_it_yourself_says_that_the_last_step_is_missing_without_a_key(ReviewMode review)
    {
        Switch(review, StylePassMode.On);

        var cut = RenderComponent<SelfHost>();

        AssertWithout(cut.Find("[data-testid='self-host'] main").TextContent.Replace("docker compose", string.Empty, StringComparison.Ordinal), NeverOnAnyPage);
        if (review == ReviewMode.On)
        {
            var sentence = cut.Find("[data-testid='self-host-final-edit']").TextContent;
            Assert.Contains("Without a key this last step is missing", sentence, StringComparison.Ordinal);
            Assert.Contains("OpenRouter", sentence, StringComparison.Ordinal);
            Assert.Contains("LLM_OPENROUTER_API_KEY", cut.Find("[data-testid='self-host-openrouter']").TextContent, StringComparison.Ordinal);
        }
        else
        {
            Assert.Empty(cut.FindAll("[data-testid='self-host-final-edit']"));
        }
    }
}
