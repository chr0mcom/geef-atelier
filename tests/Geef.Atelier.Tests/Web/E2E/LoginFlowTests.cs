using Geef.Atelier.Tests.Persistence;
using Microsoft.Playwright;
using System.Text.RegularExpressions;

namespace Geef.Atelier.Tests.Web.E2E;

[Collection("Playwright")]
public sealed class LoginFlowTests(PlaywrightFixture pw, PostgresFixture pg) : IAsyncLifetime
{
    private WebTestHost? _host;

    public async Task InitializeAsync() =>
        _host = await WebTestHost.StartAsync(pg, initialGateCount: 100, authenticated: false);

    public async Task DisposeAsync()
    {
        if (_host is not null) await _host.DisposeAsync();
    }

    [Fact]
    public async Task AnonymousAccess_Redirects_To_Login()
    {
        var page = await pw.Browser.NewPageAsync();
        try
        {
            await page.GotoAsync($"{_host!.BaseUrl}/runs");
            await page.WaitForLoadStateAsync(LoadState.NetworkIdle);

            Assert.Contains("/login", page.Url);
        }
        finally
        {
            await page.CloseAsync();
        }
    }

    [Fact]
    public async Task Login_WithInvalidCredentials_ShowsError()
    {
        var page = await pw.Browser.NewPageAsync();
        try
        {
            await page.GotoAsync($"{_host!.BaseUrl}/login");
            await page.WaitForLoadStateAsync(LoadState.NetworkIdle);

            await page.FillAsync("input#username", "wrong-user");
            await page.FillAsync("input#password", "wrong-password");
            await page.ClickAsync("button.btn-login");
            await page.WaitForLoadStateAsync(LoadState.NetworkIdle);

            var errorEl = page.Locator(".login-error");
            await errorEl.WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible });
            var errorText = await errorEl.TextContentAsync();
            Assert.Contains("Invalid credentials", errorText);
        }
        finally
        {
            await page.CloseAsync();
        }
    }

    [Fact]
    public async Task Login_WithValidCredentials_RedirectsToStart()
    {
        var page = await pw.Browser.NewPageAsync();
        try
        {
            await page.GotoAsync($"{_host!.BaseUrl}/login");
            await page.WaitForLoadStateAsync(LoadState.NetworkIdle);

            await page.FillAsync("input#username", "test-user");
            await page.FillAsync("input#password", "test-password");
            await page.ClickAsync("button.btn-login");

            await page.WaitForURLAsync(new Regex(@"/start$"), new PageWaitForURLOptions { Timeout = 15_000 });

            Assert.EndsWith("/start", page.Url);
            await page.Locator("[data-testid='start-request']").WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible });

            var userNameEl = page.Locator(".user-name");
            await userNameEl.WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible });
            var userName = await userNameEl.TextContentAsync();
            Assert.Contains("test-user", userName);
        }
        finally
        {
            await page.CloseAsync();
        }
    }

    [Fact]
    public async Task On_a_phone_the_sign_in_form_fits_and_says_what_it_asks_for_in_plain_words()
    {
        var context = await pw.Browser.NewContextAsync(new BrowserNewContextOptions { ViewportSize = new ViewportSize { Width = 360, Height = 740 } });
        var page = await context.NewPageAsync();
        try
        {
            await page.GotoAsync($"{_host!.BaseUrl}/login");
            await page.WaitForLoadStateAsync(LoadState.NetworkIdle);

            Assert.Equal(["Username", "Password"], await page.Locator(".login-card label").AllTextContentsAsync());
            Assert.Equal("Sign in", (await page.Locator("button.btn-login").TextContentAsync())!.Trim());
            Assert.True(await page.Locator("input#username").IsVisibleAsync());
            var box = await page.Locator(".login-card").BoundingBoxAsync();
            Assert.True(box!.X >= 0 && box.X + box.Width <= 360, "The sign-in form leaves the screen.");
            var overflow = await page.EvaluateAsync<int>("document.documentElement.scrollWidth - document.documentElement.clientWidth");
            Assert.True(overflow <= 0, $"The sign-in page scrolls sideways by {overflow} px.");
        }
        finally
        {
            await context.CloseAsync();
        }
    }
}
