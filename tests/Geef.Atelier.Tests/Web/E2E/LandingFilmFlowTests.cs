using Geef.Atelier.Tests.Persistence;
using Geef.Atelier.Tests.Web.Film;
using Microsoft.Playwright;

namespace Geef.Atelier.Tests.Web.E2E;

/// <summary>
/// The film on the start page in a real browser: it stands below the hero, shows its still picture without loading the film,
/// switches film, still picture and captions with the language, fits a phone, and all six files are served as what they are.
/// The test browser cannot decode H.264: here the click is only shown to start the film unmuted; that it really plays with sound is
/// checked by hand with a browser that can.
/// </summary>
[Collection("Playwright")]
public sealed class LandingFilmFlowTests(PlaywrightFixture pw, PostgresFixture pg)
{
    private const string TrackState =
        "() => [...document.querySelectorAll('.lp-film-video track')].map(t => t.getAttribute('src') + '|' + t.srclang + '|' + t.track.mode).join(';')";

    [FilmMediaTheory]
    [InlineData(1280, 900)]
    [InlineData(360, 740)]
    public async Task The_film_stands_below_the_hero_and_changes_with_the_language(int width, int height)
    {
        await using var host = await WebTestHost.StartAsync(pg, authenticated: false);
        var context = await pw.Browser.NewContextAsync(new BrowserNewContextOptions
        {
            ViewportSize = new ViewportSize { Width = width, Height = height },
            ReducedMotion = ReducedMotion.Reduce,
        });
        var page = await context.NewPageAsync();
        var requested = new List<string>();
        page.Request += (_, request) => requested.Add(new Uri(request.Url).AbsolutePath);
        try
        {
            await page.GotoAsync($"{host.BaseUrl}/");
            var film = page.Locator("#film");
            await film.WaitForAsync(new LocatorWaitForOptions { Timeout = 15_000 });

            var order = await page.EvaluateAsync<string>(
                "() => [...document.querySelectorAll('main > section')].slice(0, 3).map(s => s.id || s.dataset.testid).join(',')");
            Assert.Equal("landing-hero,film,example", order.Replace("landing-example", "example", StringComparison.Ordinal));

            await film.ScrollIntoViewIfNeededAsync();
            var video = page.Locator("[data-testid='film-video']");
            Assert.True(await video.IsVisibleAsync());
            Assert.True(await video.EvaluateAsync<bool>("v => v.paused && !v.autoplay && !v.muted"), "The film never starts on its own and is not muted.");
            Assert.True(await PictureLoadsAsync(page, "media/atelier-film-en-poster.jpg"), "The still picture does not load.");
            Assert.DoesNotContain(requested, path => path.EndsWith(".mp4", StringComparison.Ordinal));
            await ScreenshotAsync(film, $"film-en-{width}");

            // Captions that were switched on stay on after the language changes, and the new track really loads its lines.
            await video.EvaluateAsync("v => { v.textTracks[0].mode = 'showing'; }");
            await page.WaitForFunctionAsync("() => (document.querySelector('.lp-film-video').textTracks[0].cues?.length ?? 0) > 0",
                null, new PageWaitForFunctionOptions { Timeout = 15_000 });

            await page.Locator("[data-testid='film-lang-de']").ClickAsync();

            Assert.Equal("media/atelier-film-de.mp4", await page.Locator(".lp-film-video source").GetAttributeAsync("src"));
            Assert.Equal("media/atelier-film-de-poster.jpg", await video.GetAttributeAsync("poster"));
            Assert.Equal("media/atelier-film-de.vtt|de|showing", await page.EvaluateAsync<string>(TrackState));
            Assert.Equal("true", await page.Locator("[data-testid='film-lang-de']").GetAttributeAsync("aria-pressed"));
            await page.WaitForFunctionAsync(
                "() => { const c = document.querySelector('.lp-film-video track').track.cues; return !!c && c.length > 0 && c[0].text.startsWith('Ein Chatbot'); }",
                null, new PageWaitForFunctionOptions { Timeout = 15_000 });
            Assert.True(await PictureLoadsAsync(page, "media/atelier-film-de-poster.jpg"), "The German still picture does not load.");

            await page.Locator("[data-testid='film-lang-en']").ClickAsync();
            Assert.Equal("media/atelier-film-en.vtt|en|showing", await page.EvaluateAsync<string>(TrackState));

            // Records what the click asks of the player, since this browser cannot play the file itself.
            await video.EvaluateAsync("v => { v.play = () => { window.__played = { muted: v.muted, volume: v.volume }; return Promise.resolve(); }; }");
            Assert.Equal("none", await page.EvaluateAsync<string>("() => window.__played ? 'played' : 'none'"));
            await page.Locator("[data-testid='film-play']").ClickAsync();
            Assert.Equal("unmuted", await page.EvaluateAsync<string>("() => !window.__played ? 'not asked' : window.__played.muted || window.__played.volume <= 0 ? 'muted' : 'unmuted'"));
            Assert.Contains("playing", await page.Locator("[data-testid='film-stage']").GetAttributeAsync("class") ?? "", StringComparison.Ordinal);
            Assert.True(await video.EvaluateAsync<bool>("v => v.controls"));

            var overflow = await page.EvaluateAsync<int>("document.documentElement.scrollWidth - document.documentElement.clientWidth");
            Assert.True(overflow <= 0, $"The page scrolls sideways by {overflow} px.");
            var box = await film.Locator(".lp-film-frame").BoundingBoxAsync();
            Assert.True(box!.X >= 0 && box.X + box.Width <= width, "The film frame leaves the screen.");
        }
        finally
        {
            await context.CloseAsync();
        }
    }

    [FilmMediaTheory]
    [InlineData("media/atelier-film-en.mp4", "video/mp4")]
    [InlineData("media/atelier-film-de.mp4", "video/mp4")]
    public Task Each_film_is_served_as_a_film(string path, string contentType) => AssertServedAsync(path, contentType);

    [Theory]
    [InlineData("media/atelier-film-en-poster.jpg", "image/jpeg")]
    [InlineData("media/atelier-film-de-poster.jpg", "image/jpeg")]
    [InlineData("media/atelier-film-en.vtt", "text/vtt")]
    [InlineData("media/atelier-film-de.vtt", "text/vtt")]
    public Task Still_pictures_and_captions_are_served_as_what_they_are(string path, string contentType) => AssertServedAsync(path, contentType);

    private async Task AssertServedAsync(string path, string contentType)
    {
        await using var host = await WebTestHost.StartAsync(pg, authenticated: false);
        using var client = new HttpClient { BaseAddress = new Uri(host.BaseUrl + "/") };

        using var response = await client.GetAsync(path);

        Assert.Equal(System.Net.HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(contentType, response.Content.Headers.ContentType?.MediaType);
    }

    private static async Task<bool> PictureLoadsAsync(IPage page, string path) => await page.EvaluateAsync<bool>(
        "src => new Promise(done => { const i = new Image(); i.onload = () => done(i.naturalWidth === 1920); i.onerror = () => done(false); i.src = src; })",
        path);

    private static async Task ScreenshotAsync(ILocator part, string name)
    {
        if (Environment.GetEnvironmentVariable("ATELIER_SCREENSHOT_DIR") is { Length: > 0 } dir)
            await part.ScreenshotAsync(new LocatorScreenshotOptions { Path = Path.Combine(dir, $"{name}.png") });
    }
}
