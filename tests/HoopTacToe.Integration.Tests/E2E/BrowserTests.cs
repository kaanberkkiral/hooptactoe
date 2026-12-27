using System.Net;
using HoopTacToe.Infrastructure.NbaData;
using HoopTacToe.Integration.Tests.Api;
using HoopTacToe.Integration.Tests.Persistence;
using HoopTacToe.Web.Controllers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;

namespace HoopTacToe.Integration.Tests.E2E;

/// <summary>
/// Smoke tests of the web client in a real browser (Chromium, headless) against the real app on Kestrel and SQL Server:
/// register and log in, the menu, the leaderboard, and two players starting an Easy match.
/// </summary>
[Collection(SqlServerCollection.Name)]
public class BrowserTests(SqlServerFixture fixture)
{
    internal const float Timeout = 20_000;

    internal static readonly Dictionary<string, string> FastTimers = new()
    {
        ["Game:CountdownSeconds"] = "0",
        ["Game:CoinFlipSeconds"] = "0",
    };

    [RequiresBrowserFact]
    public async Task Register_Login_Menu_AndLeaderboard()
    {
        var (app, url) = await ApiTestApp.StartKestrelAsync(fixture);
        await using var _ = app;
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync();
        var page = await NewPageAsync(browser, url);

        // A validation error is shown next to its field.
        await page.GetByText("Create an account").ClickAsync();
        await page.Locator("input[name=userName]").FillAsync("ab");
        await page.Locator("input[name=email]").FillAsync("e2e@example.com");
        await page.Locator("input[name=password]").FillAsync("password1");
        await page.Locator("input[name=confirmPassword]").FillAsync("password1");
        await page.GetByRole(AriaRole.Button, new() { Name = "Create account" }).ClickAsync();
        await Assertions.Expect(page.GetByText("User name must be 3–20 characters.")).ToBeVisibleAsync();

        await page.Locator("input[name=userName]").FillAsync("e2euser");
        await page.GetByRole(AriaRole.Button, new() { Name = "Create account" }).ClickAsync();
        await Assertions.Expect(page.GetByText("Account created. You can log in now.")).ToBeVisibleAsync();

        await page.Locator("input[name=password]").FillAsync("password1");
        await page.GetByRole(AriaRole.Button, new() { Name = "Log in" }).ClickAsync();
        await Assertions.Expect(page.GetByText("Ready for a match, e2euser?")).ToBeVisibleAsync();
        await Assertions.Expect(page.GetByText("Face the photo")).ToBeVisibleAsync();

        await page.GetByRole(AriaRole.Link, new() { Name = "Leaderboard" }).ClickAsync();
        await Assertions.Expect(page.GetByRole(AriaRole.Heading, new() { Name = "Leaderboard" })).ToBeVisibleAsync();
        await Assertions.Expect(page.GetByText("Nobody has finished a Easy match yet.")).ToBeVisibleAsync();
    }

    [RequiresBrowserFact]
    [Trait("Category", "NFR-U5")]
    public async Task TwoPlayers_StartAnEasyMatch_AnswerAndFinish()
    {
        var (app, url) = await ApiTestApp.StartKestrelAsync(fixture, FastTimers, services => services
            .AddHttpClient(MatchPhotosController.HttpClientName)
            .ConfigurePrimaryHttpMessageHandler(() => new FakeImageServer()));
        await using var _ = app;
        await GameDataSeeder.SeedAsync(app.Services);
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync();
        var alice = await SignedInPageAsync(browser, url, "alice");
        var bob = await SignedInPageAsync(browser, url, "bob");

        foreach (var page in new[] { alice, bob })
        {
            await page.GetByText("Face the photo").ClickAsync();
            await page.GetByRole(AriaRole.Button, new() { Name = "Find Match · Easy" }).ClickAsync();
        }

        foreach (var page in new[] { alice, bob })
        {
            await page.WaitForURLAsync("**/#/match/*", new() { Timeout = Timeout });
            await Assertions.Expect(page.Locator(".cell img")).ToHaveCountAsync(9); // Easy: a photo in every cell
        }

        // Whoever won the coin flip picks a cell; both then see the same question with 4 names.
        var picker = await WhoPicksAsync(alice, bob);
        var other = picker == alice ? bob : alice;
        await picker.Locator(".cell.pickable").First.ClickAsync();
        await Assertions.Expect(other.Locator(".opt")).ToHaveCountAsync(4, new() { Timeout = Timeout });
        await Assertions.Expect(picker.Locator(".opt")).ToHaveCountAsync(4);

        await picker.Keyboard.PressAsync("a"); // keyboard answer
        await Assertions.Expect(picker.Locator(".banner, .cell.x, .cell.o").First).ToBeVisibleAsync(new() { Timeout = Timeout });

        await other.GetByRole(AriaRole.Button, new() { Name = "Leave match" }).ClickAsync();
        await other.GetByRole(AriaRole.Dialog).GetByRole(AriaRole.Button, new() { Name = "Leave match" }).ClickAsync();
        await Assertions.Expect(picker.GetByText("YOU WIN")).ToBeVisibleAsync(new() { Timeout = Timeout });
        await Assertions.Expect(other.GetByText("YOU LOSE")).ToBeVisibleAsync(new() { Timeout = Timeout });
    }

    [RequiresBrowserFact]
    public async Task EasyGrid_WithoutInternet_ShowsAPlaceholderInsteadOfThePhotos()
    {
        var (app, url) = await ApiTestApp.StartKestrelAsync(fixture, FastTimers, services => services
            .AddHttpClient(MatchPhotosController.HttpClientName)
            .ConfigurePrimaryHttpMessageHandler(() => new OfflineNetwork()));
        await using var _ = app;
        await GameDataSeeder.SeedAsync(app.Services);
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync();
        var alice = await SignedInPageAsync(browser, url, "alice");
        var bob = await SignedInPageAsync(browser, url, "bob");

        foreach (var page in new[] { alice, bob })
        {
            await page.GetByText("Face the photo").ClickAsync();
            await page.GetByRole(AriaRole.Button, new() { Name = "Find Match · Easy" }).ClickAsync();
        }

        await alice.WaitForURLAsync("**/#/match/*", new() { Timeout = Timeout });
        await Assertions.Expect(alice.Locator(".cell .photo-missing")).ToHaveCountAsync(9, new() { Timeout = Timeout });
        await Assertions.Expect(alice.Locator(".cell img")).ToHaveCountAsync(0);
    }

    [RequiresBrowserFact]
    public async Task ForgottenPassword_IsResetWithTheEmailedLink_EvenWhileSignedIn()
    {
        var (app, url) = await ApiTestApp.StartKestrelAsync(fixture);
        await using var _ = app;
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync();
        var signedIn = await SignedInPageAsync(browser, url, "forgetful");
        var page = await NewPageAsync(browser, url);

        await page.GetByRole(AriaRole.Link, new() { Name = "Forgot password?" }).ClickAsync();
        await page.Locator("input[name=email]").FillAsync("forgetful@example.com");
        await page.GetByRole(AriaRole.Button, new() { Name = "Send reset link" }).ClickAsync();
        await Assertions.Expect(page.GetByText("Open it within 5 minutes.")).ToBeVisibleAsync();

        // The link opens the form, also in a browser that is signed in, and the token leaves the address bar.
        var (userId, token) = app.Mails.LastLink();
        await signedIn.GotoAsync($"{url}#/reset-password/{userId}/{token}");
        await Assertions.Expect(signedIn.GetByRole(AriaRole.Heading, new() { Name = "Choose a new password" })).ToBeVisibleAsync();
        Assert.EndsWith("#/reset-password", signedIn.Url, StringComparison.Ordinal);

        await signedIn.Locator("input[name=password]").FillAsync("new-password");
        await signedIn.Locator("input[name=confirmPassword]").FillAsync("different");
        await signedIn.GetByRole(AriaRole.Button, new() { Name = "Save new password" }).ClickAsync();
        await Assertions.Expect(signedIn.GetByText("The passwords do not match.")).ToBeVisibleAsync();
        await signedIn.Locator("input[name=confirmPassword]").FillAsync("new-password");
        await signedIn.GetByRole(AriaRole.Button, new() { Name = "Save new password" }).ClickAsync();
        await Assertions.Expect(signedIn.GetByText("Your password was changed.")).ToBeVisibleAsync();

        await signedIn.Locator("input[name=userNameOrEmail]").FillAsync("forgetful");
        await signedIn.Locator("input[name=password]").FillAsync("new-password");
        await signedIn.GetByRole(AriaRole.Button, new() { Name = "Log in" }).ClickAsync();
        await Assertions.Expect(signedIn.GetByText("Ready for a match, forgetful?")).ToBeVisibleAsync();

        await page.GotoAsync($"{url}#/reset-password/{userId}/{token}");
        await Assertions.Expect(page.GetByRole(AriaRole.Heading, new() { Name = "Link expired" })).ToBeVisibleAsync();
    }

    [RequiresBrowserFact]
    public async Task Admin_BansAUser_FromTheAdminPage()
    {
        var (app, url) = await ApiTestApp.StartKestrelAsync(fixture);
        await using var _ = app;
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync();
        var player = await SignedInPageAsync(browser, url, "cheater");
        await SignedInPageAsync(browser, url, "boss");
        Assert.True(await NbaDataCommands.MakeAdminAsync(app.Services, "boss"));
        var admin = await NewPageAsync(browser, url, new() { Width = 360, Height = 740 });
        await admin.Locator("input[name=userNameOrEmail]").FillAsync("boss");
        await admin.Locator("input[name=password]").FillAsync("password1");
        await admin.GetByRole(AriaRole.Button, new() { Name = "Log in" }).ClickAsync();
        await admin.GetByRole(AriaRole.Link, new() { Name = "Admin" }).ClickAsync();

        await Assertions.Expect(admin.GetByText("Nobody is banned.")).ToBeVisibleAsync();
        await admin.GetByRole(AriaRole.Searchbox).FillAsync("chea");
        await Assertions.Expect(admin.GetByRole(AriaRole.Cell, new() { Name = "boss", Exact = true })).ToHaveCountAsync(0);
        await admin.GetByRole(AriaRole.Button, new() { Name = "Ban cheater" }).ClickAsync();
        await admin.GetByRole(AriaRole.Dialog).Locator("input").FillAsync("Insults");
        await admin.GetByRole(AriaRole.Button, new() { Name = "Ban and delete" }).ClickAsync();

        await Assertions.Expect(admin.GetByText("No user found.")).ToBeVisibleAsync();
        await Assertions.Expect(admin.GetByRole(AriaRole.Cell, new() { Name = "Insults" })).ToBeVisibleAsync();
        Assert.True(await admin.EvaluateAsync<bool>("document.documentElement.scrollWidth <= innerWidth"), "The admin page scrolls sideways on a phone.");
        await player.GetByRole(AriaRole.Link, new() { Name = "Leaderboard" }).ClickAsync();
        await player.ReloadAsync();
        await Assertions.Expect(player.GetByRole(AriaRole.Heading, new() { Name = "Log in" })).ToBeVisibleAsync();
    }

    /// <param name="viewport">Window size; Playwright's default desktop size (1280×720) if null.</param>
    internal static async Task<IPage> NewPageAsync(IBrowser browser, Uri url, ViewportSize? viewport = null)
    {
        var context = await browser.NewContextAsync(new() { IgnoreHTTPSErrors = true, ViewportSize = viewport }); // test certificate
        context.SetDefaultTimeout(Timeout);
        var page = await context.NewPageAsync();
        await page.GotoAsync(url.ToString());
        return page;
    }

    internal static async Task<IPage> SignedInPageAsync(IBrowser browser, Uri url, string userName, ViewportSize? viewport = null)
    {
        var page = await NewPageAsync(browser, url, viewport);
        await page.GetByText("Create an account").ClickAsync();
        await page.Locator("input[name=userName]").FillAsync(userName);
        await page.Locator("input[name=email]").FillAsync($"{userName}@example.com");
        await page.Locator("input[name=password]").FillAsync("password1");
        await page.Locator("input[name=confirmPassword]").FillAsync("password1");
        await page.GetByRole(AriaRole.Button, new() { Name = "Create account" }).ClickAsync();
        await Assertions.Expect(page.GetByText("Account created. You can log in now.")).ToBeVisibleAsync();
        await page.Locator("input[name=password]").FillAsync("password1");
        await page.GetByRole(AriaRole.Button, new() { Name = "Log in" }).ClickAsync();
        await Assertions.Expect(page.GetByText($"Ready for a match, {userName}?")).ToBeVisibleAsync();
        return page;
    }

    internal static async Task<IPage> WhoPicksAsync(IPage first, IPage second)
    {
        var until = DateTime.UtcNow.AddMilliseconds(Timeout);
        while (DateTime.UtcNow < until)
        {
            foreach (var page in new[] { first, second })
            {
                if (await page.Locator(".cell.pickable").CountAsync() > 0)
                {
                    return page;
                }
            }

            await Task.Delay(100);
        }

        throw new TimeoutException("Nobody was asked to pick a cell.");
    }

    internal sealed class FakeImageServer : HttpMessageHandler
    {
        // A 1×1 transparent PNG.
        private static readonly byte[] Png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg==");

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var content = new ByteArrayContent(Png);
            content.Headers.ContentType = new("image/png");
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = content });
        }
    }

    /// <summary>No internet: every photo request fails before it reaches a server.</summary>
    private sealed class OfflineNetwork : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            throw new HttpRequestException("No such host is known.");
    }
}
