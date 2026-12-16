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
        var context = await ContextAsync(host, "vellum", 1280, 900, ReducedMotion.NoPreference);
        var page = await context.NewPageAsync();
        try
        {
            await page.GotoAsync($"{host.BaseUrl}/");
            var flow = page.Locator("[data-testid='landing-flow']");
            await flow.ScrollIntoViewIfNeededAsync();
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
