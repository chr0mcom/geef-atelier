using Bunit;
using Bunit.TestDoubles;
using Geef.Atelier.Web.Components.Pages;
using Geef.Atelier.Web.Components.UI.Landing;
using Geef.Atelier.Web.Display;

namespace Geef.Atelier.Tests.Web.Components;

/// <summary>
/// The scenes of the start page (the night atelier of the hero, the picture bands, the bench beside the steps, the envelope
/// of the closing) are decoration on top of a page that says everything in words. They are hidden from screen readers, complete
/// without a script, made of pictures the application serves itself, and they show no step that is switched off.
/// </summary>
public sealed class LandingScenesTests : TestContext
{
    private static HowItWorksFeatures Features(bool questions = true, FactCheckOffer factCheck = FactCheckOffer.ReportsOnly, bool styleEdit = true) => new(
        ForSignedInPerson: false, Questions: questions, MaxQuestions: 3, ChangeText: true, MaxVersions: 10, WebResearch: false,
        FactCheck: factCheck, SumsInFiles: true, UploadThroughAssistant: true,
        MaxFiles: 10, MaxFileBytes: 26_214_400, FullTextChars: 150_000, MapChars: 600_000,
        Reviewed: styleEdit, MaxReviewVersions: styleEdit ? 4 : 0, StyleEdit: styleEdit);

    [Fact]
    public void Every_scene_is_hidden_from_screen_readers_and_its_pictures_need_no_description()
    {
        this.AddTestAuthorization().SetNotAuthorized();

        var cut = RenderComponent<Landing>();

        foreach (var selector in new[] { ".lp-scene", ".lp-flow-bench", ".lp-flow-rail", ".lp-env-stage", ".lp-close-light", ".lp-film-light", ".aud-pic", ".lp-pic" })
            Assert.Equal("true", cut.Find(selector).GetAttribute("aria-hidden"));
        Assert.Equal(2, cut.FindAll(".lp-band-img").Count);
        Assert.All(cut.FindAll(".lp-band-img, .lp-band-scrim, .lp-deckle, canvas"), e => Assert.NotNull(e.Closest("[aria-hidden='true']")));
        // Hero, two bands, the bench, one still life for each of the five groups, and the drawer beside the privacy text.
        Assert.Equal(10, cut.FindAll(".landing img").Count);
        Assert.Equal(cut.FindAll(".aud").Count, cut.FindAll(".aud .aud-pic img").Count);
        Assert.All(cut.FindAll(".landing img"), img => Assert.NotNull(img.Closest("[aria-hidden='true']")));
        Assert.All(cut.FindAll(".landing img"), img => Assert.Equal("", img.GetAttribute("alt")));
        // The heads of the two sections stay ordinary text on their bands.
        Assert.Null(cut.Find("#lp-steps-title").Closest("[aria-hidden='true']"));
        Assert.Null(cut.Find("#lp-caps-title").Closest("[aria-hidden='true']"));
    }

    [Fact]
    public void The_film_continues_the_night_of_the_hero_and_the_papers_on_the_bench_lie_in_the_light()
    {
        this.AddTestAuthorization().SetNotAuthorized();

        var cut = RenderComponent<Landing>();

        Assert.Contains("lp-night", cut.Find("#film").ClassList);
        Assert.Contains("lp-night", cut.Find(".lp-bench").ClassList);
        Assert.Contains("lp-day", cut.Find(".lp-live").ClassList);
    }

    [Theory]
    [InlineData("vellum", "dark")]
    [InlineData("noir", "light")]
    [InlineData("petrol", "sand")]
    public void Small_places_use_the_bolder_drawing_of_the_brand_mark(string palette, string mark)
    {
        var webRoot = Path.Combine(RepositoryRoot(), "src", "Geef.Atelier.Web", "wwwroot");
        var css = File.ReadAllText(Path.Combine(webRoot, "atelier.css"));
        var start = css.IndexOf($"html.palette-{palette}", StringComparison.Ordinal);
        var block = css[start..css.IndexOf("\n}", start, StringComparison.Ordinal)];

        Assert.Contains($"--brand-mark-small: url('/img/brand/mark-{mark}-small.svg')", block, StringComparison.Ordinal);
        Assert.Contains($"url('/img/brand/mark-{mark}.png')", block, StringComparison.Ordinal);
        Assert.True(File.Exists(Path.Combine(webRoot, "img", "brand", $"mark-{mark}-small.svg")));
    }

    [Fact]
    public void Every_picture_of_the_scenes_is_served_by_the_application_in_two_sizes_and_only_the_first_loads_at_once()
    {
        this.AddTestAuthorization().SetNotAuthorized();
        var webRoot = Path.Combine(RepositoryRoot(), "src", "Geef.Atelier.Web", "wwwroot");

        var images = RenderComponent<Landing>().FindAll(".landing img");

        foreach (var img in images)
        {
            var sources = img.GetAttribute("srcset")!.Split(',').Select(part => part.Trim().Split(' ')[0]).Append(img.GetAttribute("src")!).Distinct().ToList();
            Assert.Equal(2, sources.Count);
            foreach (var source in sources)
            {
                Assert.StartsWith("img/landing/", source, StringComparison.Ordinal);
                Assert.True(File.Exists(Path.Combine(webRoot, source.Replace('/', Path.DirectorySeparatorChar))), $"{source} is not in wwwroot.");
            }
            Assert.NotNull(img.GetAttribute("width"));
            Assert.NotNull(img.GetAttribute("height"));
        }
        Assert.Null(images[0].GetAttribute("loading"));
        Assert.Equal("high", images[0].GetAttribute("fetchpriority"));
        Assert.All(images.Skip(1), img => Assert.Equal("lazy", img.GetAttribute("loading")));
    }

    [Fact]
    public void The_scenes_type_the_request_of_the_example_and_show_its_email()
    {
        var hero = RenderComponent<LandingHero>(p => p.Add(c => c.Features, Features()));
        var steps = RenderComponent<LandingSteps>(p => p.Add(c => c.Features, Features()));
        var example = RenderComponent<LandingExample>(p => p.Add(c => c.Features, Features()));

        Assert.Equal(LandingExample.Request, example.Find(".ex-slip").TextContent);
        Assert.Equal(LandingExample.Request, hero.Find("[data-typed]").TextContent);
        Assert.Equal(LandingExample.Request, steps.Find("[data-typed]").TextContent);
        var subject = example.Find(".proof-subject").TextContent;
        Assert.Equal(subject, hero.Find(".lp-letter .subj").TextContent);
        Assert.Equal(subject, steps.Find(".live-sheet .subj").TextContent);
        // On the bench every gap and the doubtful sentence carry their note, in the words of the example.
        Assert.Equal(["Fill in", "Fill in", "From your answer", "May not be backed", "Fill in"], steps.FindAll(".live-sheet .nt").Select(n => n.TextContent));
        Assert.Empty(hero.FindAll(".lp-letter .nt"));
    }

    [Fact]
    public void Without_questions_no_scene_shows_a_question_or_an_answer()
    {
        var hero = RenderComponent<LandingHero>(p => p.Add(c => c.Features, Features(questions: false)));
        var steps = RenderComponent<LandingSteps>(p => p.Add(c => c.Features, Features(questions: false)));

        foreach (var text in new[] { hero.Find(".lp-scene").TextContent, steps.Find(".lp-flow-bench").TextContent })
        {
            Assert.DoesNotContain("asks first", text, StringComparison.Ordinal);
            Assert.DoesNotContain("first time", text, StringComparison.Ordinal);
            Assert.DoesNotContain("From your answer", text, StringComparison.Ordinal);
        }
        Assert.Empty(hero.FindAll(".lp-float--q"));
        Assert.Empty(steps.FindAll(".live-q"));
    }

    [Fact]
    public void Without_the_fact_check_no_scene_marks_the_sentence_nobody_gave()
    {
        var hero = RenderComponent<LandingHero>(p => p.Add(c => c.Features, Features(factCheck: FactCheckOffer.NotShown)));
        var steps = RenderComponent<LandingSteps>(p => p.Add(c => c.Features, Features(factCheck: FactCheckOffer.NotShown)));

        Assert.Empty(hero.FindAll(".wavy"));
        Assert.Empty(steps.FindAll(".wavy, .nt.flag"));
        Assert.DoesNotContain("May not be backed", steps.Find(".lp-flow-bench").TextContent, StringComparison.Ordinal);
        // The sentence itself stays: the writer added it either way, as the example says.
        Assert.Contains("I already reported it by phone on Tuesday.", hero.Find(".lp-letter").TextContent, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_bench_speaks_of_edited_wording_only_where_that_step_exists(bool styleEdit)
    {
        var steps = RenderComponent<LandingSteps>(p => p.Add(c => c.Features, Features(styleEdit: styleEdit)));

        Assert.Equal(styleEdit ? 1 : 0, steps.FindAll(".lp-flow-bench .wc").Count);
        Assert.Equal(steps.FindAll(".lp-flow-step").Count, steps.FindAll(".lp-flow-rail i").Count);
        Assert.Equal(steps.Find(".lp-flow-retry-label").TextContent, steps.Find(".lp-flow-pill").TextContent);
    }

    [Fact]
    public void The_closing_stands_in_its_end_state_so_that_it_is_complete_without_a_script()
    {
        var cut = RenderComponent<LandingClosing>(p => p.Add(c => c.Features, Features()));

        var closing = cut.Find("section");
        Assert.Contains("is-done", closing.ClassList);
        Assert.Contains("is-static", closing.ClassList);
        Assert.DoesNotContain("is-armed", closing.ClassList);
        Assert.Equal(["lp-env", "s1", "s2", "s3", "s4", "s5"], cut.Find(".lp-env").ClassList);
        Assert.Equal("Start with one sentence.", cut.Find("h2").TextContent);
        Assert.Null(cut.Find("h2").GetAttribute("aria-label"));
    }

    [Fact]
    public void Only_the_start_page_puts_the_bar_and_the_footer_into_the_night_palette()
    {
        this.AddTestAuthorization().SetNotAuthorized();

        var landing = RenderComponent<Landing>();
        Assert.Contains("lp-night", landing.Find(".lp-nav").ClassList);
        Assert.Contains("lp-night", landing.Find(".lp-footer").ClassList);

        Assert.DoesNotContain("lp-night", RenderComponent<LandingNav>().Find(".lp-nav").ClassList);
        Assert.DoesNotContain("lp-night", RenderComponent<LandingFooter>().Find(".lp-footer").ClassList);
    }

    private static string RepositoryRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Geef.Atelier.slnx")))
            dir = dir.Parent;
        return dir!.FullName;
    }
}
