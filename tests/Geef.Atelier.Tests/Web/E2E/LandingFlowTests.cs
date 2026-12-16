using Geef.Atelier.Core.Configuration;
using Geef.Atelier.Tests.Persistence;
using Geef.Atelier.Web.Components.Pages;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;

namespace Geef.Atelier.Tests.Web.E2E;

/// <summary>
/// The start page in a real browser: readable on a desktop and on a phone in a light and a dark theme without sideways scrolling,
/// layout shift or text below the contrast minimum, the way to start is visible at once and reachable with the keyboard, the steps
/// play once and end with every step marked, and a signed-in person is led to a new text instead of the sign-in page.
/// </summary>
[Collection("Playwright")]
public sealed class LandingFlowTests(PlaywrightFixture pw, PostgresFixture pg)
{
    public static TheoryData<string, int, int> Views => new()
    {
        { "vellum", 1280, 900 },
        { "noir", 1280, 900 },
        { "vellum", 360, 740 },
        { "noir", 360, 740 },
    };

    [Theory]
    [MemberData(nameof(Views))]
    public async Task Signed_out_the_page_fits_keeps_its_contrast_and_shows_the_way_to_start(string palette, int width, int height)
    {
        await using var host = await WebTestHost.StartAsync(pg, authenticated: false, configureServices: Shipped);
        var context = await ContextAsync(host, palette, width, height, ReducedMotion.Reduce);
        var page = await context.NewPageAsync();
        try
        {
            await page.GotoAsync($"{host.BaseUrl}/");
            await page.Locator("[data-testid='landing']").WaitForAsync(new LocatorWaitForOptions { Timeout = 15_000 });

            var start = page.Locator("[data-testid='landing-hero-start']");
            Assert.True(await start.IsVisibleAsync());
            Assert.Equal("/login", await start.GetAttributeAsync("href"));
            var box = await start.BoundingBoxAsync();
            Assert.NotNull(box);
            Assert.True(box!.Y + box.Height <= height, $"The way to start is below the first screen ({box.Y + box.Height} px of {height} px).");
            Assert.Equal(Landing.Title, await page.TitleAsync());
            Assert.Equal(Landing.Description, await page.Locator("meta[name='description']").GetAttributeAsync("content"));

            await AssertNoLayoutShiftAsync(page);
            await page.AssertContrastAsync($"{palette}-{width}", "[data-testid='landing']");
            await AssertNavigationIsOpaqueAsync(page);
            await AssertFitsAsync(page, $"signed-out-{palette}-{width}");
        }
        finally
        {
            await context.CloseAsync();
        }
    }

    [Theory]
    [MemberData(nameof(Views))]
    public async Task The_page_host_it_yourself_fits_and_keeps_its_contrast(string palette, int width, int height)
    {
        await using var host = await WebTestHost.StartAsync(pg, authenticated: false, configureServices: Shipped);
        var context = await ContextAsync(host, palette, width, height, ReducedMotion.Reduce);
        var page = await context.NewPageAsync();
        try
        {
            await page.GotoAsync($"{host.BaseUrl}/self-host");
            await page.Locator("[data-testid='self-host']").WaitForAsync(new LocatorWaitForOptions { Timeout = 15_000 });

            await page.AssertContrastAsync($"self-host-{palette}-{width}", "[data-testid='self-host']");
            var overflow = await page.EvaluateAsync<int>("document.documentElement.scrollWidth - document.documentElement.clientWidth");
            if (Environment.GetEnvironmentVariable("ATELIER_SCREENSHOT_DIR") is { Length: > 0 } dir)
                await page.ScreenshotAsync(new PageScreenshotOptions { Path = Path.Combine(dir, $"self-host-{palette}-{width}.png"), FullPage = true });
            Assert.True(overflow <= 0, $"The page scrolls sideways by {overflow} px.");
        }
        finally
        {
            await context.CloseAsync();
        }
    }

    [Theory]
    [InlineData(ReviewMode.On, 6)]
    [InlineData(ReviewMode.Off, 5)]
    public async Task The_steps_play_once_and_end_with_every_step_marked(ReviewMode review, int steps)
    {
        await using var host = await WebTestHost.StartAsync(pg, authenticated: false, configureServices: services =>
        {
            Shipped(services);
            services.PostConfigure<ReviewOptions>(o => o.Mode = review);
        });
        // Narrower than the pinned scene needs: the steps are a list here, marked once when they come into view, and the
        // bench above them plays the example by itself.
        var context = await ContextAsync(host, "vellum", 1000, 900, ReducedMotion.NoPreference);
        var page = await context.NewPageAsync();
        try
        {
            await page.GotoAsync($"{host.BaseUrl}/");
            var flow = page.Locator("[data-testid='landing-flow']");
            await flow.ScrollIntoViewIfNeededAsync();
            Assert.DoesNotContain("is-pinned", await flow.GetAttributeAsync("class") ?? "", StringComparison.Ordinal);
            Assert.Contains("is-played", await flow.GetAttributeAsync("class") ?? "", StringComparison.Ordinal);
            Assert.True(await page.Locator("[data-testid='landing-flow-bench']").IsVisibleAsync());
            await page.WaitForFunctionAsync(
                "() => { const s = [...document.querySelectorAll('.lp-flow-step')]; return s.length > 0 && s.every(x => x.classList.contains('has-passed')); }",
                null, new PageWaitForFunctionOptions { Timeout = 15_000 });
            Assert.Equal(steps, await page.Locator(".lp-flow-step").CountAsync());
            Assert.Equal(0, await page.Locator(".lp-flow-step.is-active").CountAsync());
            Assert.Contains("run", await flow.GetAttributeAsync("class") ?? "", StringComparison.Ordinal);
        }
        finally
        {
            await context.CloseAsync();
        }
    }

    [Theory]
    [InlineData(ReviewMode.On, 6, "vellum")]
    [InlineData(ReviewMode.Off, 5, "noir")]
    public async Task On_a_wide_screen_the_scroll_plays_the_steps_and_the_bench_beside_them(ReviewMode review, int steps, string palette)
    {
        await using var host = await WebTestHost.StartAsync(pg, authenticated: false, configureServices: services =>
        {
            Shipped(services);
            services.PostConfigure<ReviewOptions>(o => o.Mode = review);
        });
        var context = await ContextAsync(host, palette, 1280, 900, ReducedMotion.NoPreference);
        var page = await context.NewPageAsync();
        try
        {
            await page.GotoAsync($"{host.BaseUrl}/");
            await page.Locator("[data-testid='landing']").WaitForAsync(new LocatorWaitForOptions { Timeout = 15_000 });
            var flow = page.Locator("[data-testid='landing-flow']");
            Assert.Contains("is-pinned", await flow.GetAttributeAsync("class") ?? "", StringComparison.Ordinal);
            Assert.Equal(steps, await page.Locator(".lp-flow-step").CountAsync());

            // share = how far the block has been scrolled through, from its first step (0) to past its last (1)
            async Task ScrollToAsync(double share) => await page.EvaluateAsync(
                """
                share => {
                    const flow = document.querySelector('.lp-flow'), stick = flow.querySelector('.lp-flow-stick');
                    const top = flow.getBoundingClientRect().top + scrollY - parseFloat(getComputedStyle(stick).top);
                    scrollTo(0, top + (flow.offsetHeight - stick.offsetHeight) * share);
                }
                """, share);
            async Task<string> ShownAsync() => await page.EvaluateAsync<string>("[...document.querySelectorAll('.lp-flow-step.is-shown')].map(s => s.dataset.step).join(',')");

            await ScrollToAsync(0.01);
            await page.WaitForFunctionAsync("() => document.querySelector('.lp-flow-step.is-shown')?.dataset.step === 'ask'");
            Assert.True(await page.Locator("[data-testid='landing-flow-bench']").IsVisibleAsync());
            Assert.True(await page.Locator(".lp-flow-step[data-step='ask'] .name").IsVisibleAsync());
            Assert.Equal(1, await page.Locator(".lp-flow-step.is-active").CountAsync());
            Assert.Equal(0, await page.Locator(".lp-flow-step.has-passed").CountAsync());
            // The sheet of the bench has not come yet, and nothing is sealed.
            Assert.Contains("pre-sheet", await page.Locator(".lp-live").GetAttributeAsync("class") ?? "", StringComparison.Ordinal);
            Assert.Contains("pre-seal", await page.Locator(".lp-live").GetAttributeAsync("class") ?? "", StringComparison.Ordinal);

            await ScrollToAsync(0.5);
            await page.WaitForFunctionAsync("() => { const s = document.querySelector('.lp-flow-step.is-shown'); return s && s.dataset.step !== 'ask' && s.dataset.step !== 'result'; }");
            Assert.DoesNotContain(",", await ShownAsync(), StringComparison.Ordinal);
            // The block stays in place while its steps change: it is pinned below the top bar.
            var bar = await page.Locator(".lp-nav").BoundingBoxAsync();
            var pinned = await page.Locator(".lp-flow-stick").BoundingBoxAsync();
            Assert.Equal(bar!.Y + bar.Height, pinned!.Y, 1.5);
            await page.WaitForTimeoutAsync(900);   // the change from one step to the next
            await page.AssertContrastAsync($"pinned-{palette}", "[data-testid='landing-flow']");

            await ScrollToAsync(1);
            await page.WaitForFunctionAsync(
                "() => { const s = [...document.querySelectorAll('.lp-flow-step')]; return s.every(x => x.classList.contains('has-passed')); }",
                null, new PageWaitForFunctionOptions { Timeout = 15_000 });
            Assert.Equal("result", await ShownAsync());
            Assert.Equal(0, await page.Locator(".lp-flow-step.is-active").CountAsync());
            var bench = await page.Locator(".lp-live").GetAttributeAsync("class") ?? "";
            Assert.DoesNotContain("pre-", bench, StringComparison.Ordinal);
            Assert.Equal("read", await page.Locator(".lp-live").GetAttributeAsync("data-phase"));
            await AssertFitsAsync(page, $"pinned-{palette}");

            // Scrolling back takes the steps back as well.
            await ScrollToAsync(0.01);
            await page.WaitForFunctionAsync("() => document.querySelector('.lp-flow-step.is-shown')?.dataset.step === 'ask'");
            Assert.Equal(0, await page.Locator(".lp-flow-step.has-passed").CountAsync());
        }
        finally
        {
            await context.CloseAsync();
        }
    }

    [Theory]
    [InlineData("vellum", 1280, 900)]
    [InlineData("noir", 360, 740)]
    public async Task The_closing_plays_once_and_ends_sealed_with_its_headline_and_the_way_to_start(string palette, int width, int height)
    {
        await using var host = await WebTestHost.StartAsync(pg, authenticated: false, configureServices: Shipped);
        var context = await ContextAsync(host, palette, width, height, ReducedMotion.NoPreference);
        var page = await context.NewPageAsync();
        try
        {
            await page.GotoAsync($"{host.BaseUrl}/");
            await page.Locator("[data-testid='landing']").WaitForAsync(new LocatorWaitForOptions { Timeout = 15_000 });
            var closing = page.Locator("[data-testid='landing-closing']");
            // Before it comes into view it waits at its beginning: nothing folded, nothing sealed.
            Assert.Contains("is-armed", await closing.GetAttributeAsync("class") ?? "", StringComparison.Ordinal);
            Assert.Equal("lp-env", await page.Locator(".lp-env").GetAttributeAsync("class"));

            await page.Locator("[data-testid='landing-closing-start']").ScrollIntoViewIfNeededAsync();
            await page.WaitForFunctionAsync(
                "() => document.querySelector('.lp-close').classList.contains('is-done') && getComputedStyle(document.querySelector('.lp-close .actions')).opacity === '1'",
                null, new PageWaitForFunctionOptions { Timeout = 15_000 });
            Assert.Equal("lp-env s1 s2 s3 s4 s5", await page.Locator(".lp-env").GetAttributeAsync("class"));
            Assert.Equal("Start with one sentence.", await page.Locator("#lp-close-title").GetAttributeAsync("aria-label"));
            Assert.Equal("Start with one sentence.", (await page.Locator("#lp-close-title").InnerTextAsync()).Replace("\n", " ", StringComparison.Ordinal));
            await page.WaitForFunctionAsync("() => [...document.querySelectorAll('.lp-close .fc')].every(c => getComputedStyle(c).opacity === '1')");
            Assert.True(await page.Locator("[data-testid='landing-closing-start']").IsVisibleAsync());
            await page.AssertContrastAsync($"closing-{palette}-{width}", "[data-testid='landing-closing']");
            var overflow = await page.EvaluateAsync<int>("document.documentElement.scrollWidth - document.documentElement.clientWidth");
            Assert.True(overflow <= 0, $"The page scrolls sideways by {overflow} px.");
        }
        finally
        {
            await context.CloseAsync();
        }
    }

    [Theory]
    [InlineData(844, 340)]
    [InlineData(1280, 560)]
    public async Task On_a_low_screen_the_closing_shows_the_way_to_start_as_well(int width, int height)
    {
        await using var host = await WebTestHost.StartAsync(pg, authenticated: false, configureServices: Shipped);
        var context = await ContextAsync(host, "vellum", width, height, ReducedMotion.NoPreference);
        var page = await context.NewPageAsync();
        try
        {
            await page.GotoAsync($"{host.BaseUrl}/");
            await page.Locator("[data-testid='landing']").WaitForAsync(new LocatorWaitForOptions { Timeout = 15_000 });
            await page.EvaluateAsync("document.querySelector('.lp-env-stage').scrollIntoView({ block: 'center' })");
            await page.WaitForFunctionAsync(
                "() => getComputedStyle(document.querySelector('.lp-close .actions')).opacity === '1'",
                null, new PageWaitForFunctionOptions { Timeout = 15_000 });
        }
        finally
        {
            await context.CloseAsync();
        }
    }

    [Fact]
    public async Task The_keyboard_reaches_a_visible_button_in_the_closing_at_once()
    {
        await using var host = await WebTestHost.StartAsync(pg, authenticated: false, configureServices: Shipped);
        var context = await ContextAsync(host, "vellum", 1280, 900, ReducedMotion.NoPreference);
        var page = await context.NewPageAsync();
        try
        {
            await page.GotoAsync($"{host.BaseUrl}/");
            await page.Locator("[data-testid='landing']").WaitForAsync(new LocatorWaitForOptions { Timeout = 15_000 });
            await page.Locator("[data-testid='landing-closing-start']").FocusAsync();
            Assert.Equal("1", await page.EvaluateAsync<string>("getComputedStyle(document.querySelector('.lp-close .actions')).opacity"));
        }
        finally
        {
            await context.CloseAsync();
        }
    }

    [Theory]
    [InlineData(1280, 900, "landing-motion")]
    [InlineData(390, 844, "landing-motion-bench")]
    public async Task The_scenes_that_repeat_themselves_can_be_paused_and_played_again(int width, int height, string button)
    {
        await using var host = await WebTestHost.StartAsync(pg, authenticated: false, configureServices: Shipped);
        var context = await ContextAsync(host, "vellum", width, height, ReducedMotion.NoPreference);
        var page = await context.NewPageAsync();
        try
        {
            await page.GotoAsync($"{host.BaseUrl}/");
            var pause = page.Locator($"[data-testid='{button}']");
            await pause.ScrollIntoViewIfNeededAsync();
            await page.WaitForTimeoutAsync(2500);
            await pause.ClickAsync();
            Assert.Equal("Play motion", await pause.TextContentAsync());
            await page.WaitForTimeoutAsync(400);

            const string State = "() => document.querySelector('.lp-scene').innerHTML + document.querySelector('.lp-live').outerHTML";
            var before = await page.EvaluateAsync<string>(State);
            await page.WaitForTimeoutAsync(2000);
            Assert.Equal(before, await page.EvaluateAsync<string>(State));

            await pause.ClickAsync();
            Assert.Equal("Pause motion", await pause.TextContentAsync());
            await page.WaitForFunctionAsync($"before => ({State})() !== before", before, new PageWaitForFunctionOptions { Timeout = 15_000 });
        }
        finally
        {
            await context.CloseAsync();
        }
    }

    [Fact]
    public async Task The_scenes_play_as_well_when_the_start_page_is_reached_by_a_link()
    {
        await using var host = await WebTestHost.StartAsync(pg, authenticated: false, configureServices: Shipped);
        var context = await ContextAsync(host, "vellum", 1280, 900, ReducedMotion.NoPreference);
        var page = await context.NewPageAsync();
        try
        {
            foreach (var path in new[] { "/", "/self-host" })
            {
                await page.GotoAsync($"{host.BaseUrl}{path}");
                await page.EvaluateAsync("window.before = true");
                await page.Locator(".lp-nav a.brand").ClickAsync();
                await page.WaitForFunctionAsync("() => !window.before && !!document.querySelector('.lp-scene.is-live') && !!document.querySelector('.lp-flow.is-pinned')",
                    null, new PageWaitForFunctionOptions { Timeout = 15_000 });
            }
        }
        finally
        {
            await context.CloseAsync();
        }
    }

    [Theory]
    [InlineData("vellum", 390, 844)]
    [InlineData("noir", 390, 844)]
    [InlineData("vellum", 820, 1100)]
    public async Task On_a_narrow_screen_the_bench_plays_the_example_by_itself_up_to_the_seal(string palette, int width, int height)
    {
        await using var host = await WebTestHost.StartAsync(pg, authenticated: false, configureServices: Shipped);
        var context = await ContextAsync(host, palette, width, height, ReducedMotion.NoPreference);
        var page = await context.NewPageAsync();
        try
        {
            await page.GotoAsync($"{host.BaseUrl}/");
            await page.Locator("[data-testid='landing']").WaitForAsync(new LocatorWaitForOptions { Timeout = 15_000 });
            // Out of view the example waits at its beginning.
            var bench = page.Locator(".lp-live");
            Assert.Contains("pre-sheet", await bench.GetAttributeAsync("class") ?? "", StringComparison.Ordinal);

            await page.EvaluateAsync("document.querySelector('.lp-bench').scrollIntoView({ block: 'center' })");
            await page.WaitForFunctionAsync("() => !document.querySelector('.lp-live').className.includes('pre-')", null, new PageWaitForFunctionOptions { Timeout = 40_000 });
            Assert.Equal("read", await bench.GetAttributeAsync("data-phase"));
            await page.WaitForTimeoutAsync(1200);
            await page.AssertContrastAsync($"played-{palette}-{width}", "[data-testid='landing-flow-bench']");
            await AssertFitsAsync(page, $"played-{palette}-{width}");
            // Every line of the email lies on its sheet.
            Assert.True(await page.EvaluateAsync<bool>(
                "() => { const s = document.querySelector('.live-sheet').getBoundingClientRect(), d = document.querySelector('.live-sheet .dls').getBoundingClientRect();"
                + " return [...document.querySelectorAll('.live-sheet .row')].every(r => { const b = r.getBoundingClientRect(); return b.bottom <= d.top + 1 && b.right <= s.right + 1; }); }"));
        }
        finally
        {
            await context.CloseAsync();
        }
    }

    [Theory]
    [InlineData("vellum")]
    [InlineData("noir")]
    public async Task The_top_bar_wears_the_night_over_the_night_scenes_and_the_palette_of_the_page_elsewhere(string palette)
    {
        await using var host = await WebTestHost.StartAsync(pg, authenticated: false, configureServices: Shipped);
        var context = await ContextAsync(host, palette, 1280, 900, ReducedMotion.Reduce);
        var page = await context.NewPageAsync();
        try
        {
            await page.GotoAsync($"{host.BaseUrl}/");
            await page.Locator("[data-testid='landing']").WaitForAsync(new LocatorWaitForOptions { Timeout = 15_000 });
            async Task<bool> NightAsync() => await page.EvaluateAsync<bool>("document.querySelector('.lp-nav').classList.contains('lp-night')");
            async Task<string> BarColourAsync() => await page.EvaluateAsync<string>("getComputedStyle(document.querySelector('.lp-nav')).backgroundColor");

            Assert.True(await NightAsync());
            Assert.Equal(await page.EvaluateAsync<string>("getComputedStyle(document.querySelector('.lp-hero')).backgroundColor"), await BarColourAsync());

            // The film is shown in the dark, so the bar keeps the night over it.
            if (await page.Locator("#film").CountAsync() > 0)
            {
                await page.EvaluateAsync("scrollTo(0, document.querySelector('#film').getBoundingClientRect().top + scrollY + 40)");
                await page.WaitForTimeoutAsync(200);
                Assert.True(await NightAsync());
            }

            // A section of the page at the very top of the window: nothing of a night scene is left under the bar.
            await page.EvaluateAsync("scrollTo(0, document.querySelector('#example').getBoundingClientRect().top + scrollY)");
            await page.WaitForFunctionAsync("() => !document.querySelector('.lp-nav').classList.contains('lp-night')");
            // The colour changes over a moment; then the bar has the ground of the page.
            await page.WaitForFunctionAsync("() => getComputedStyle(document.querySelector('.lp-nav')).backgroundColor === getComputedStyle(document.body).backgroundColor");
            await AssertNavigationIsOpaqueAsync(page);
            await page.AssertContrastAsync($"bar-page-{palette}", ".lp-nav");

            await page.EvaluateAsync("scrollTo(0, document.documentElement.scrollHeight)");
            await page.WaitForFunctionAsync("() => document.querySelector('.lp-nav').classList.contains('lp-night')");
            await page.WaitForFunctionAsync("() => getComputedStyle(document.querySelector('.lp-nav')).backgroundColor === getComputedStyle(document.querySelector('.lp-close')).backgroundColor");
            Assert.True(await NightAsync());
            await AssertNavigationIsOpaqueAsync(page);
            await page.AssertContrastAsync($"bar-night-{palette}", ".lp-nav");
        }
        finally
        {
            await context.CloseAsync();
        }
    }

    [Theory]
    [InlineData(1280, 900)]
    [InlineData(1920, 1080)]
    [InlineData(360, 740)]
    public async Task The_email_of_the_hero_lies_on_the_sheet_of_the_picture(int width, int height)
    {
        await using var host = await WebTestHost.StartAsync(pg, authenticated: false, configureServices: Shipped);
        var context = await ContextAsync(host, "vellum", width, height, ReducedMotion.Reduce);
        var page = await context.NewPageAsync();
        try
        {
            await page.GotoAsync($"{host.BaseUrl}/");
            await page.Locator("[data-testid='landing-hero-scene']").WaitForAsync(new LocatorWaitForOptions { Timeout = 15_000 });

            // Where the letter lies, as shares of the picture: the sheet takes its lower right part (corners at 38 % to 94 %
            // of the width and 54 % to 95 % of the height). A letter that lost its scale would lie far outside.
            var shares = await page.EvaluateAsync<double[]>(
                """
                () => {
                    const plate = document.querySelector('.lp-scene-plate').getBoundingClientRect();
                    const letter = document.querySelector('.lp-letter').getBoundingClientRect();
                    return [(letter.left - plate.left) / plate.width, (letter.right - plate.left) / plate.width,
                            (letter.top - plate.top) / plate.height, (letter.bottom - plate.top) / plate.height, plate.width / plate.height];
                }
                """);
            Assert.InRange(shares[0], 0.36, 0.40);
            Assert.InRange(shares[1], 0.92, 0.96);
            Assert.InRange(shares[2], 0.52, 0.57);
            Assert.InRange(shares[3], 0.93, 0.97);
            Assert.Equal(2688d / 1520d, shares[4], 2);
            Assert.True(await page.Locator(".lp-letter").IsVisibleAsync());
            await AssertFitsAsync(page, $"hero-{width}");
        }
        finally
        {
            await context.CloseAsync();
        }
    }

    [Theory]
    [InlineData(1280, 900)]
    [InlineData(360, 740)]
    public async Task Without_a_script_the_page_is_complete_and_nothing_is_hidden(int width, int height)
    {
        await using var host = await WebTestHost.StartAsync(pg, authenticated: false, configureServices: Shipped);
        var context = await pw.Browser.NewContextAsync(new BrowserNewContextOptions
        {
            ViewportSize = new ViewportSize { Width = width, Height = height },
            JavaScriptEnabled = false,
        });
        var page = await context.NewPageAsync();
        try
        {
            await page.GotoAsync($"{host.BaseUrl}/");
            await page.Locator("[data-testid='landing']").WaitForAsync(new LocatorWaitForOptions { Timeout = 15_000 });
            await page.WaitForTimeoutAsync(2600);   // the hero has risen

            Assert.True(await page.Locator("[data-testid='landing-hero-start']").IsVisibleAsync());
            Assert.Equal(0, await page.Locator(".rv, .is-armed, .is-live, .is-pinned").CountAsync());
            foreach (var selector in new[] { ".lp-hero h1", ".lp-letter .subj", ".lp-flow-step[data-step='result'] .name", "#lp-caps-title", "#lp-close-title", ".lp-close .actions", ".lp-env .env-seal" })
            {
                // Shown means: it takes room, and neither it nor anything around it is hidden or faded out.
                var shown = await page.Locator(selector).First.EvaluateAsync<bool>(
                    """
                    el => {
                        const box = el.getBoundingClientRect();
                        if (box.width < 4 || box.height < 4) return false;
                        for (let e = el; e; e = e.parentElement) {
                            const cs = getComputedStyle(e);
                            if (parseFloat(cs.opacity) < 0.5 || cs.visibility === 'hidden' || cs.display === 'none') return false;
                        }
                        return true;
                    }
                    """);
                Assert.True(shown, $"{selector} is not shown.");
            }
            Assert.False(await page.Locator("[data-testid='landing-flow-bench']").IsVisibleAsync());
        }
        finally
        {
            await context.CloseAsync();
        }
    }

    [Fact]
    public async Task The_way_to_start_and_the_ways_in_can_be_reached_with_the_keyboard()
    {
        await using var host = await WebTestHost.StartAsync(pg, authenticated: false, configureServices: Shipped);
        var context = await ContextAsync(host, "noir", 1280, 900, ReducedMotion.Reduce);
        var page = await context.NewPageAsync();
        try
        {
            await page.GotoAsync($"{host.BaseUrl}/");
            await page.Locator("[data-testid='landing']").WaitForAsync(new LocatorWaitForOptions { Timeout = 15_000 });

            await TabToAsync(page, "landing-hero-start", 20);
            Assert.NotEqual("none", await page.EvaluateAsync<string>("getComputedStyle(document.activeElement).outlineStyle"));

            await page.Locator("[data-testid='landing-for-whom-assistant'] a").FocusAsync();
            Assert.NotEqual("none", await page.EvaluateAsync<string>("getComputedStyle(document.activeElement).outlineStyle"));
            await page.Keyboard.PressAsync("Enter");
            await page.Locator("[data-testid='how-it-works']").WaitForAsync(new LocatorWaitForOptions { Timeout = 15_000 });
            Assert.EndsWith("/how-it-works#assistant", page.Url, StringComparison.Ordinal);
        }
        finally
        {
            await context.CloseAsync();
        }
    }

    [Theory]
    [InlineData("vellum")]
    [InlineData("noir")]
    public async Task On_a_phone_the_three_links_of_the_top_bar_open_as_a_menu(string palette)
    {
        await using var host = await WebTestHost.StartAsync(pg, authenticated: false, configureServices: Shipped);
        var context = await ContextAsync(host, palette, 360, 740, ReducedMotion.Reduce);
        var page = await context.NewPageAsync();
        try
        {
            await page.GotoAsync($"{host.BaseUrl}/");
            await page.Locator("[data-testid='landing']").WaitForAsync(new LocatorWaitForOptions { Timeout = 15_000 });

            var menu = page.Locator("[data-testid='landing-nav-menu']");
            var forWhom = page.Locator("[data-testid='landing-nav-for-whom']");
            Assert.True(await menu.IsVisibleAsync());
            Assert.False(await forWhom.IsVisibleAsync());
            var button = await menu.BoundingBoxAsync();
            Assert.True(button!.Width >= 36 && button.Height >= 36, $"The menu button is too small to tap ({button.Width} x {button.Height} px).");

            await menu.ClickAsync();
            Assert.True(await forWhom.IsVisibleAsync());
            Assert.True(await page.Locator("[data-testid='landing-how-it-works']").IsVisibleAsync());
            await page.AssertContrastAsync($"menu-{palette}-360", "[data-testid='landing-nav-links']");
            await AssertFitsAsync(page, $"menu-{palette}-360");

            // A link to a section of this page closes the menu and jumps there.
            await forWhom.ClickAsync();
            await page.WaitForFunctionAsync("() => !document.querySelector('.lp-nav .midnav').matches(':popover-open')");
            Assert.EndsWith("/#for-whom", page.Url, StringComparison.Ordinal);

            // The keyboard opens it as well, and Escape closes it.
            await page.Locator("[data-testid='landing-nav-enter']").FocusAsync();
            await page.Keyboard.PressAsync("Tab");
            Assert.Equal("landing-nav-menu", await page.EvaluateAsync<string?>("document.activeElement?.getAttribute('data-testid')"));
            Assert.NotEqual("none", await page.EvaluateAsync<string>("getComputedStyle(document.activeElement).outlineStyle"));
            await page.Keyboard.PressAsync("Enter");
            Assert.True(await forWhom.IsVisibleAsync());
            await page.Keyboard.PressAsync("Escape");
            Assert.False(await forWhom.IsVisibleAsync());
        }
        finally
        {
            await context.CloseAsync();
        }
    }

    [Fact]
    public async Task On_a_wide_screen_the_three_links_stand_in_the_top_bar_and_there_is_no_menu_button()
    {
        await using var host = await WebTestHost.StartAsync(pg, authenticated: false, configureServices: Shipped);
        var context = await ContextAsync(host, "vellum", 1280, 900, ReducedMotion.Reduce);
        var page = await context.NewPageAsync();
        try
        {
            await page.GotoAsync($"{host.BaseUrl}/");
            await page.Locator("[data-testid='landing']").WaitForAsync(new LocatorWaitForOptions { Timeout = 15_000 });

            Assert.False(await page.Locator("[data-testid='landing-nav-menu']").IsVisibleAsync());
            var bar = await page.Locator(".lp-nav").BoundingBoxAsync();
            foreach (var id in new[] { "landing-how-it-works", "landing-nav-for-whom" })
            {
                var link = page.Locator($"[data-testid='{id}']");
                Assert.True(await link.IsVisibleAsync());
                var box = await link.BoundingBoxAsync();
                Assert.True(box!.Y >= bar!.Y && box.Y + box.Height <= bar.Y + bar.Height, $"{id} stands outside the top bar.");
            }
        }
        finally
        {
            await context.CloseAsync();
        }
    }

    [Theory]
    [InlineData(1280, 900)]
    [InlineData(360, 740)]
    public async Task A_signed_in_person_is_led_to_a_new_text(int width, int height)
    {
        await using var host = await WebTestHost.StartAsync(pg, configureServices: Shipped);
        var context = await ContextAsync(host, "vellum", width, height, ReducedMotion.Reduce);
        var page = await context.NewPageAsync();
        try
        {
            await page.GotoAsync($"{host.BaseUrl}/");
            await page.Locator("[data-testid='landing']").WaitForAsync(new LocatorWaitForOptions { Timeout = 15_000 });

            Assert.Equal("/start", await page.Locator("[data-testid='landing-hero-start']").GetAttributeAsync("href"));
            Assert.True(await page.Locator("[data-testid='landing-nav-start']").IsVisibleAsync());
            Assert.Equal(0, await page.Locator("[data-testid='landing-hero-account']").CountAsync());
            await AssertFitsAsync(page, $"signed-in-vellum-{width}");
        }
        finally
        {
            await context.CloseAsync();
        }
    }

    private static async Task TabToAsync(IPage page, string testId, int maxTabs)
    {
        for (var i = 0; i < maxTabs; i++)
        {
            await page.Keyboard.PressAsync("Tab");
            if (await page.EvaluateAsync<string?>("document.activeElement?.getAttribute('data-testid')") == testId)
                return;
        }
        Assert.Fail($"{testId} could not be reached with {maxTabs} presses of Tab.");
    }

    private static void Shipped(IServiceCollection services)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Geef.Atelier.slnx")))
            dir = dir.Parent;
        var shipped = new ConfigurationBuilder()
            .AddJsonFile(Path.Combine(dir!.FullName, "src", "Geef.Atelier.Web", "appsettings.json"), optional: false, reloadOnChange: false)
            .Build();
        services.Configure<OrderOptions>(shipped.GetSection(OrderOptions.SectionName));
        services.Configure<IntakeOptions>(shipped.GetSection(IntakeOptions.SectionName));
        services.Configure<ResearchOptions>(shipped.GetSection(ResearchOptions.SectionName));
        services.Configure<DirectOptions>(shipped.GetSection(DirectOptions.SectionName));
        services.Configure<UploadOptions>(shipped.GetSection(UploadOptions.SectionName));
        services.Configure<UiOptions>(shipped.GetSection(UiOptions.SectionName));
        services.Configure<ReviewOptions>(shipped.GetSection(ReviewOptions.SectionName));
        services.Configure<StylePassOptions>(shipped.GetSection(StylePassOptions.SectionName));
    }

    private async Task<IBrowserContext> ContextAsync(WebTestHost host, string palette, int width, int height, ReducedMotion motion)
    {
        var context = await pw.Browser.NewContextAsync(new BrowserNewContextOptions
        {
            ViewportSize = new ViewportSize { Width = width, Height = height },
            ReducedMotion = motion,
        });
        await context.AddCookiesAsync([new Cookie { Name = "Atelier.Theme", Value = palette, Url = host.BaseUrl }]);
        return context;
    }

    private static async Task AssertNoLayoutShiftAsync(IPage page)
    {
        var shift = await page.EvaluateAsync<string>(
            """
            () => new Promise(resolve => {
                let total = 0; const nodes = [];
                new PerformanceObserver(list => { for (const e of list.getEntries()) if (!e.hadRecentInput) { total += e.value;
                    for (const s of e.sources || []) nodes.push((s.node && (s.node.className || s.node.nodeName)) + ':' + e.value.toFixed(3) + '@' + Math.round(e.startTime)); } })
                    .observe({ type: 'layout-shift', buffered: true });
                setTimeout(() => resolve(total.toFixed(3) + ' ' + nodes.join(' | ')), 1500);
            })
            """);
        Assert.True(double.Parse(shift.Split(' ')[0], System.Globalization.CultureInfo.InvariantCulture) < 0.05, $"The page shifted its layout by {shift}.");
    }

    private static async Task AssertNavigationIsOpaqueAsync(IPage page)
    {
        var alpha = await page.EvaluateAsync<double>(
            """
            () => {
                const nav = document.querySelector('.lp-nav');
                const ctx = document.createElement('canvas').getContext('2d');
                ctx.fillStyle = 'rgba(0,0,0,0)'; ctx.fillStyle = getComputedStyle(nav).backgroundColor; ctx.fillRect(0, 0, 1, 1);
                return ctx.getImageData(0, 0, 1, 1).data[3] / 255 * parseFloat(getComputedStyle(nav).opacity);
            }
            """);
        Assert.True(alpha >= 0.999, $"The sticky navigation lets the page show through (opacity {alpha:0.00}).");
    }

    private static async Task AssertFitsAsync(IPage page, string name)
    {
        var overflow = await page.EvaluateAsync<int>("document.documentElement.scrollWidth - document.documentElement.clientWidth");
        if (Environment.GetEnvironmentVariable("ATELIER_SCREENSHOT_DIR") is { Length: > 0 } dir)
        {
            await page.ScreenshotAsync(new PageScreenshotOptions { Path = Path.Combine(dir, $"landing-{name}.png"), FullPage = true });
            foreach (var part in new[] { "film", "example", "steps", "rely", "for-whom" })
            {
                if (part == "film" && await page.Locator("#film").CountAsync() == 0) continue;
                await page.Locator($"#{part}").ScrollIntoViewIfNeededAsync();
                await page.ScreenshotAsync(new PageScreenshotOptions { Path = Path.Combine(dir, $"landing-{name}-{part}.png") });
            }
        }
        Assert.True(overflow <= 0, $"The page ({name}) scrolls sideways by {overflow} px.");
    }
}
