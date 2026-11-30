using Geef.Atelier.Application.Orders;
using Geef.Atelier.Core.Configuration;
using Geef.Atelier.Core.Domain.Orders;
using ReviewViewData = Geef.Atelier.Tests.Orders.ReviewViewData;
using Geef.Atelier.Tests.Persistence;
using Geef.Atelier.Tests.Web.Components.Orders;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;

namespace Geef.Atelier.Tests.Web.E2E;

/// <summary>
/// The review rounds in a real browser: under a finished text the plan, every round with its checks and the final style edit are
/// readable on a desktop and on a phone, in a light and a dark theme, without sideways scrolling or text below the contrast minimum;
/// the advice is folded and opens with the keyboard. The public pages with review rounds switched on fit as well. The order service
/// is an in-memory fake with an invented text.
/// </summary>
[Collection("Playwright")]
public sealed class ReviewedDisplayFlowTests(PlaywrightFixture pw, PostgresFixture pg)
{
    private const string User = "test-user";

    [Theory]
    [InlineData("vellum", 1280, 900)]
    [InlineData("noir", 360, 740)]
    [InlineData("vellum", 360, 740)]
    public async Task The_checks_of_a_text_are_readable_and_the_advice_opens_with_the_keyboard(string palette, int width, int height)
    {
        var orders = new FakeOrderService();
        var view = orders.Add(User, OrderTestData.View(OrderDisplayState.DeliveredWithOpenPoints));
        var report = ReviewViewData.Report();
        orders.SetResult(HonestResultData.Full(view) with
        {
            Checks = OrderCheckLines.Build(report, hasOpenPoints: true),
            Review = OrderCheckLines.Review(report, firstVersionWords: 140),
        });
        await using var host = await WebTestHost.StartAsync(pg, configureServices: s => s.AddSingleton<IOrderService>(orders));
        var context = await ContextAsync(host, palette, width, height);
        var page = await context.NewPageAsync();
        try
        {
            await page.GotoAsync($"{host.BaseUrl}/orders/{view.OrderId}");
            await page.Locator("[data-testid='order-page'][data-interactive='true']").WaitForAsync(new LocatorWaitForOptions { Timeout = 15_000 });

            Assert.Equal(3, await page.Locator("[data-testid='order-review-round']").CountAsync());
            Assert.True(await page.Locator("[data-testid='order-review-style']").IsVisibleAsync());
            var advice = page.Locator("[data-testid='order-review-advice']");
            Assert.False(await advice.Locator("[data-testid='order-review-advice-line']").IsVisibleAsync());
            await advice.Locator("summary").FocusAsync();
            await page.Keyboard.PressAsync("Enter");
            Assert.True(await advice.Locator("[data-testid='order-review-advice-line']").IsVisibleAsync());
            var rounds = page.Locator("[data-testid='order-review-rounds']");
            Assert.False(await rounds.Locator("[data-testid='order-review-round']").First.IsVisibleAsync());
            await rounds.Locator("> summary").FocusAsync();
            await page.Keyboard.PressAsync("Enter");
            Assert.True(await rounds.Locator("[data-testid='order-review-round']").First.IsVisibleAsync());
            foreach (var fold in await page.Locator("[data-testid='order-review-advisor-note'] summary, [data-testid='order-review-reasons'] summary").AllAsync())
                await fold.ClickAsync();

            await page.AssertContrastAsync($"review-{palette}-{width}", "[data-testid='order-checks']");
            await AssertFitsAsync(page, $"review-{palette}-{width}");
        }
        finally
        {
            await context.CloseAsync();
        }
    }

    [Theory]
    [InlineData("/", "[data-testid='landing']", "vellum", 360)]
    [InlineData("/", "[data-testid='landing']", "noir", 1100)]
    [InlineData("/", "[data-testid='landing']", "vellum", 1440)]
    [InlineData("/how-it-works", "[data-testid='how-it-works']", "vellum", 360)]
    [InlineData("/self-host", "[data-testid='self-host']", "noir", 360)]
    [InlineData("/privacy", ".lp-legal-page", "vellum", 360)]
    public async Task With_review_rounds_the_public_pages_fit_and_keep_their_contrast(string path, string root, string palette, int width)
    {
        await using var host = await WebTestHost.StartAsync(pg, authenticated: false, configureServices: ReviewedShipped);
        var context = await ContextAsync(host, palette, width, 800);
        var page = await context.NewPageAsync();
        try
        {
            await page.GotoAsync(host.BaseUrl + path);
            await page.Locator(root).First.WaitForAsync(new LocatorWaitForOptions { Timeout = 15_000 });

            if (path == "/")
                Assert.Equal(6, await page.Locator(".lp-flow-step").CountAsync());
            var name = $"reviewed{path.Replace('/', '-')}-{palette}-{width}";
            if (path != "/privacy")
                await page.AssertContrastAsync(name, root);
            await AssertFitsAsync(page, name);
            if (path == "/" && Environment.GetEnvironmentVariable("ATELIER_SCREENSHOT_DIR") is { Length: > 0 } dir)
            {
                await page.Locator("#steps").ScrollIntoViewIfNeededAsync();
                await page.Locator("#steps").ScreenshotAsync(new LocatorScreenshotOptions { Path = Path.Combine(dir, $"{name}-steps.png") });
            }
        }
        finally
        {
            await context.CloseAsync();
        }
    }

    private static void ReviewedShipped(IServiceCollection services)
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
        services.Configure<ReviewOptions>(o => o.Mode = ReviewMode.On);
        services.Configure<StylePassOptions>(o => o.Mode = StylePassMode.On);
    }

    private async Task<IBrowserContext> ContextAsync(WebTestHost host, string palette, int width, int height)
    {
        var context = await pw.Browser.NewContextAsync(new BrowserNewContextOptions
        {
            ViewportSize = new ViewportSize { Width = width, Height = height },
            ReducedMotion = ReducedMotion.Reduce,
        });
        await context.AddCookiesAsync([new Cookie { Name = "Atelier.Theme", Value = palette, Url = host.BaseUrl }]);
        return context;
    }

    private static async Task AssertFitsAsync(IPage page, string name)
    {
        var overflow = await page.EvaluateAsync<int>("document.documentElement.scrollWidth - document.documentElement.clientWidth");
        if (Environment.GetEnvironmentVariable("ATELIER_SCREENSHOT_DIR") is { Length: > 0 } dir)
            await page.ScreenshotAsync(new PageScreenshotOptions { Path = Path.Combine(dir, $"{name}.png"), FullPage = true });
        Assert.True(overflow <= 0, $"The page ({name}) scrolls sideways by {overflow} px.");
    }
}
