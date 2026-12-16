using Bunit;
using Bunit.TestDoubles;
using Geef.Atelier.Web.Components.Pages;
using Geef.Atelier.Web.Components.UI.Landing;
using Geef.Atelier.Web.Display;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;

namespace Geef.Atelier.Tests.Web.Components;

public sealed class LandingPageTests : TestContext
{
    [Fact]
    public void LandingFilm_WithoutTheFilms_LeavesTheSectionOut()
    {
        Services.AddSingleton(new LandingFilmFiles(Present: false));

        var cut = RenderComponent<LandingFilm>();

        Assert.Empty(cut.FindAll("#film, video, source"));
    }

    [Theory]
    [InlineData(true, true, true)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    [InlineData(false, false, false)]
    public void LandingFilmFiles_NeedBothFilms(bool english, bool german, bool present)
    {
        var root = Directory.CreateTempSubdirectory("film-files-").FullName;
        try
        {
            Directory.CreateDirectory(Path.Combine(root, "media"));
            if (english) File.WriteAllText(Path.Combine(root, "media", "atelier-film-en.mp4"), "film");
            if (german) File.WriteAllText(Path.Combine(root, "media", "atelier-film-de.mp4"), "film");
            using var files = new PhysicalFileProvider(root);

            Assert.Equal(present, LandingFilmFiles.In(files).Present);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private void SetupAnonymous()
    {
        this.AddTestAuthorization().SetNotAuthorized();
    }

    private void SetupAuthenticated(string username = "stefan")
    {
        this.AddTestAuthorization().SetAuthorized(username);
    }

    // ── Nav ──────────────────────────────────────────────────────────────

    [Fact]
    public void LandingNav_RendersSignInLinkToLogin()
    {
        var cut = RenderComponent<LandingNav>();
        var link = cut.Find("a.signin");
        Assert.Equal("/login", link.GetAttribute("href"));
    }

    [Fact]
    public void LandingNav_SignedIn_OffersMyWorkAndANewText()
    {
        this.AddTestAuthorization().SetAuthorized("someone");
        var cut = RenderComponent<LandingNav>();
        Assert.Equal("/work", cut.Find("[data-testid='landing-nav-my-work']").GetAttribute("href"));
        Assert.Equal("/start", cut.Find("[data-testid='landing-nav-start']").GetAttribute("href"));
        Assert.Empty(cut.FindAll("a[href='/login']"));
    }

    [Fact]
    public void LandingNav_RendersCTALinkToLogin()
    {
        var cut = RenderComponent<LandingNav>();
        var cta = cut.Find("a.lp-cta");
        Assert.Equal("/login", cta.GetAttribute("href"));
    }

    [Fact]
    public void LandingNav_MidNavLinksPointToAnchors()
    {
        var cut = RenderComponent<LandingNav>();
        var midLinks = cut.FindAll(".midnav a");
        // Absolute (/#…) so the links also resolve from the public stub pages,
        // where the nav is shared but the anchor targets live on the landing page.
        Assert.Contains(midLinks, a => a.GetAttribute("href") == "/how-it-works");
        Assert.Contains(midLinks, a => a.GetAttribute("href") == "/#for-whom");
        Assert.DoesNotContain(midLinks, a => a.GetAttribute("href") == "/#teams");
        Assert.Contains(midLinks, a => a.GetAttribute("href") == "/self-host");
        Assert.DoesNotContain(midLinks, a => a.TextContent.Contains("crew", StringComparison.OrdinalIgnoreCase) || a.TextContent.Contains("Manuscript", StringComparison.Ordinal));
    }

    [Fact]
    public void LandingNav_OffersTheThreeLinksAsAMenuThatNeedsNoScript()
    {
        var cut = RenderComponent<LandingNav>();

        // The button names the links as its popover, so a narrow screen opens them without a script.
        var links = cut.Find(".midnav");
        var button = cut.Find("[data-testid='landing-nav-menu']");
        Assert.True(links.HasAttribute("popover"));
        Assert.Equal(links.Id, button.GetAttribute("popovertarget"));
        Assert.Equal("button", button.GetAttribute("type"));
        Assert.Equal("Menu", button.GetAttribute("aria-label"));
        Assert.Equal("", button.TextContent.Trim());
        Assert.Equal(3, cut.FindAll(".midnav a").Count);
    }

    // ── Hero ─────────────────────────────────────────────────────────────

    private static HowItWorksFeatures Everyone(bool signedIn = false) => new(
        ForSignedInPerson: signedIn, Questions: true, MaxQuestions: 3, ChangeText: true, MaxVersions: 10, WebResearch: false,
        FactCheck: FactCheckOffer.ReportsOnly, SumsInFiles: true, UploadThroughAssistant: true,
        MaxFiles: 10, MaxFileBytes: 26_214_400, FullTextChars: 150_000, MapChars: 600_000);

    [Fact]
    public void LandingHero_SaysWhatItIsInTheHeadline()
    {
        var cut = RenderComponent<LandingHero>(p => p.Add(c => c.Features, Everyone()));
        Assert.Equal("A finished text, and what you still need to check.", cut.Find("h1").TextContent.Trim());
        Assert.Equal("Writes your letters, emails and notices", cut.Find(".colophon-row").TextContent.Trim());
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(false, false)]
    public void LandingHero_KeepsASpaceBetweenTheSentencesOfTheIntroduction(bool questions, bool reviewed)
    {
        var cut = RenderComponent<LandingHero>(p => p.Add(c => c.Features, Everyone() with { Questions = questions, Reviewed = reviewed }));

        var text = System.Text.RegularExpressions.Regex.Replace(cut.Find("[data-testid='landing-hero-sub']").TextContent, @"\s+", " ").Trim();

        // The sentences come from separate blocks; two of them once ran together ("open.Several").
        Assert.DoesNotMatch(@"[.!?][A-Za-z]", text);
        Assert.Equal(reviewed, text.Contains(". Several separate checks read it", StringComparison.Ordinal));
        Assert.EndsWith(". You decide what to send.", text, StringComparison.Ordinal);
    }

    [Fact]
    public void LandingHero_SignedOut_StartsAtTheSignInPageAndSaysWhoSetsUpAccounts()
    {
        var cut = RenderComponent<LandingHero>(p => p.Add(c => c.Features, Everyone()));
        Assert.Equal("/login", cut.Find("[data-testid='landing-hero-start']").GetAttribute("href"));
        Assert.Equal("/how-it-works", cut.Find("[data-testid='landing-hero-how']").GetAttribute("href"));
        Assert.Contains("administrators", cut.Find("[data-testid='landing-hero-account']").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void LandingHero_SignedIn_StartsANewText()
    {
        var cut = RenderComponent<LandingHero>(p => p.Add(c => c.Features, Everyone(signedIn: true)));
        Assert.Equal("/start", cut.Find("[data-testid='landing-hero-start']").GetAttribute("href"));
        Assert.Empty(cut.FindAll("[data-testid='landing-hero-account']"));
    }

    [Fact]
    public void LandingHero_RendersTheNightAtelierHiddenFromScreenReaders()
    {
        var cut = RenderComponent<LandingHero>(p => p.Add(c => c.Features, Everyone()));
        Assert.Equal("true", cut.Find(".lp-scene").GetAttribute("aria-hidden"));
        Assert.Equal("", cut.Find(".lp-scene img").GetAttribute("alt"));
        Assert.Contains("lp-night", cut.Find("section").ClassList);
    }

    // ── Steps ────────────────────────────────────────────────────────────

    [Fact]
    public void LandingSteps_ShowsFiveStepsWithQuestionsAndFourWithout()
    {
        var with = RenderComponent<LandingSteps>(p => p.Add(c => c.Features, Everyone()));
        Assert.Equal(5, with.FindAll(".lp-flow-step").Count);
        Assert.Equal("Five steps from your words to your text.", with.Find("h2").TextContent);

        var without = RenderComponent<LandingSteps>(p => p.Add(c => c.Features, Everyone() with { Questions = false }));
        Assert.Equal(4, without.FindAll(".lp-flow-step").Count);
        Assert.Empty(without.FindAll("[data-step='questions']"));
    }

    [Fact]
    public void LandingSteps_TheOneMoreTryArcSpansFromTheCheckBackToTheWriter()
    {
        var with = RenderComponent<LandingSteps>(p => p.Add(c => c.Features, Everyone()));
        var style = with.Find("[data-testid='landing-flow']").GetAttribute("style");
        Assert.Contains("--steps: 5", style, StringComparison.Ordinal);
        Assert.Contains("--retry-from: 40%", style, StringComparison.Ordinal);
        Assert.Contains("--retry-to: 40%", style, StringComparison.Ordinal);

        var without = RenderComponent<LandingSteps>(p => p.Add(c => c.Features, Everyone() with { Questions = false }));
        var style4 = without.Find("[data-testid='landing-flow']").GetAttribute("style");
        Assert.Contains("--retry-from: 25%", style4, StringComparison.Ordinal);
        Assert.Contains("--retry-to: 50%", style4, StringComparison.Ordinal);
    }

    // ── Capabilities ─────────────────────────────────────────────────────

    [Fact]
    public void LandingCapabilities_RendersSixCardsAndTheLimits()
    {
        var cut = RenderComponent<LandingCapabilities>(p => p.Add(c => c.Features, Everyone()));
        Assert.Equal(6, cut.FindAll(".cap").Count);
        Assert.Contains("150,000 characters (roughly 60 pages)", cut.Find("[data-testid='landing-cap-files']").TextContent, StringComparison.Ordinal);
        cut.Find("[data-testid='landing-limits']");
    }

    // ── Film ─────────────────────────────────────────────────────────────

    [Fact]
    public void LandingFilm_RendersVideoWithMp4SourceAndPoster()
    {
        var cut = RenderComponent<LandingFilm>();
        var video = cut.Find(".lp-film-video");
        Assert.Equal("media/atelier-film-en-poster.jpg", video.GetAttribute("poster"));
        var source = cut.Find(".lp-film-video source");
        Assert.Equal("media/atelier-film-en.mp4", source.GetAttribute("src"));
        Assert.Equal("video/mp4", source.GetAttribute("type"));
        Assert.Equal("none", video.GetAttribute("preload"));
        Assert.False(video.HasAttribute("autoplay"));
        Assert.False(video.HasAttribute("muted"));
    }

    [Fact]
    public void LandingFilm_HasCaptionsThatAreOffUntilAskedFor()
    {
        var cut = RenderComponent<LandingFilm>();
        var track = Assert.Single(cut.FindAll(".lp-film-video track"));
        Assert.Equal("captions", track.GetAttribute("kind"));
        Assert.Equal("media/atelier-film-en.vtt", track.GetAttribute("src"));
        Assert.Equal("en", track.GetAttribute("srclang"));
        Assert.Equal("English", track.GetAttribute("label"));
        Assert.False(track.HasAttribute("default"));
    }

    [Fact]
    public void LandingFilm_HasPlayOverlayButton()
    {
        var cut = RenderComponent<LandingFilm>();
        var play = cut.Find(".lp-film-play");
        Assert.Equal("button", play.GetAttribute("type"));
    }

    [Fact]
    public void LandingFilm_HasEnglishAndGermanLanguageToggle()
    {
        var cut = RenderComponent<LandingFilm>();
        var en = cut.Find(".lp-film-lang[data-lang=en]");
        var de = cut.Find(".lp-film-lang[data-lang=de]");
        Assert.Contains("is-active", en.GetAttribute("class"));
        Assert.DoesNotContain("is-active", de.GetAttribute("class"));
    }

    [Theory]
    [InlineData("en", "English")]
    [InlineData("de", "Deutsch")]
    public void LandingFilm_VideoCarriesFilmPosterAndCaptionsOfEachLanguage(string language, string label)
    {
        var cut = RenderComponent<LandingFilm>();
        var video = cut.Find(".lp-film-video");
        Assert.Equal($"media/atelier-film-{language}.mp4", video.GetAttribute($"data-src-{language}"));
        Assert.Equal($"media/atelier-film-{language}-poster.jpg", video.GetAttribute($"data-poster-{language}"));
        Assert.Equal($"media/atelier-film-{language}.vtt", video.GetAttribute($"data-track-{language}"));
        Assert.Equal(label, video.GetAttribute($"data-track-label-{language}"));
    }

    [Fact]
    public void LandingFilm_LangButtonsAndStageShareTheFrame()
    {
        // landing.js scopes the language toggle to the .lp-film-frame ancestor of
        // the stage; the buttons must live in that same frame or the toggle is dead.
        var cut = RenderComponent<LandingFilm>();
        var frame = cut.Find(".lp-film-frame");
        Assert.NotNull(frame.QuerySelector(".lp-film-langs .lp-film-lang"));
        Assert.NotNull(frame.QuerySelector(".lp-film-stage .lp-film-video"));
    }

    [Fact]
    public void LandingFilm_SaysWhatTheFilmShowsAndNothingAboutAnEarlierVersion()
    {
        var cut = RenderComponent<LandingFilm>();
        Assert.Equal("One request, from the first sentence to the finished email. The example is made up.",
            cut.Find(".lp-film-head .lp-lede").TextContent.Trim());
        Assert.DoesNotContain("earlier version", cut.Markup, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("geef-film", cut.Markup, StringComparison.Ordinal);
        Assert.DoesNotContain("one-minute", cut.Markup, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void LandingFilm_EveryLengthOnTheSectionComesFromTheOneConstant()
    {
        var cut = RenderComponent<LandingFilm>();
        var seconds = LandingFilm.LengthSeconds;
        Assert.Equal($"The film · {seconds} seconds", cut.Find(".lp-film-head .lp-eyebrow").TextContent.Trim());
        Assert.Equal($"Reel · {seconds / 60:00}:{seconds % 60:00}", cut.Find(".lp-film-colophon-r").TextContent.Trim());
        Assert.Equal($"Watch the film · {seconds}s", cut.Find(".lp-film-play-label").TextContent.Trim());
    }

    [Fact]
    public void Landing_TheFilmStandsDirectlyBelowTheHeroAndBeforeTheExample()
    {
        SetupAnonymous();
        var sections = RenderComponent<Landing>().FindAll("main > section");
        Assert.Equal("landing-hero", sections[0].GetAttribute("data-testid"));
        Assert.Equal("film", sections[1].Id);
        Assert.Equal("landing-example", sections[2].GetAttribute("data-testid"));
    }

    // ── Closing ──────────────────────────────────────────────────────────

    [Fact]
    public void LandingClosing_CTALinksToLogin()
    {
        var cut = RenderComponent<LandingClosing>(p => p.Add(c => c.Features, Everyone()));
        Assert.Equal("/login", cut.Find("[data-testid='landing-closing-start']").GetAttribute("href"));
    }

    [Fact]
    public void LandingClosing_SignedIn_LinksToStart()
    {
        var cut = RenderComponent<LandingClosing>(p => p.Add(c => c.Features, Everyone(signedIn: true)));
        Assert.Equal("/start", cut.Find("[data-testid='landing-closing-start']").GetAttribute("href"));
    }

    // ── Landing page (auth routing) ───────────────────────────────────────

    [Fact]
    public void Landing_Anonymous_RendersPageContent()
    {
        SetupAnonymous();
        var cut = RenderComponent<Landing>();
        cut.Find(".landing");
    }

    [Fact]
    public void Landing_Anonymous_DoesNotRedirect()
    {
        SetupAnonymous();
        var nav = Services.GetRequiredService<FakeNavigationManager>();
        RenderComponent<Landing>();
        Assert.Equal("http://localhost/", nav.Uri);
    }

    [Fact]
    public void Landing_Authenticated_StaysReachableWithoutRedirect()
    {
        SetupAuthenticated();
        var nav = Services.GetRequiredService<FakeNavigationManager>();
        RenderComponent<Landing>();
        Assert.Equal("http://localhost/", nav.Uri);
    }
}
