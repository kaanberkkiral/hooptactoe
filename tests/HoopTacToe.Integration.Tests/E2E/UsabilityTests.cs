using HoopTacToe.Integration.Tests.Api;
using HoopTacToe.Integration.Tests.Persistence;
using HoopTacToe.Web.Controllers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using static HoopTacToe.Integration.Tests.E2E.BrowserTests;

namespace HoopTacToe.Integration.Tests.E2E;

/// <summary>
/// RAD usability requirements (NFR-U1 – NFR-U5) checked in a real browser (Chromium, headless) against the real app.
/// One player uses a desktop window, the other the smallest supported phone width (360 px).
/// </summary>
[Collection(SqlServerCollection.Name)]
public class UsabilityTests(SqlServerFixture fixture)
{
    private static readonly ViewportSize Phone = new() { Width = 360, Height = 740 };

    [RequiresBrowserFact]
    [Trait("Category", "NFR-U1")]
    public async Task MatchSearch_StartsWithAtMostTwoClicksFromTheMainMenu()
    {
        var (app, url) = await ApiTestApp.StartKestrelAsync(fixture);
        await using var _ = app;
        await GameDataSeeder.SeedAsync(app.Services);
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync();
        var page = await SignedInPageAsync(browser, url, "clicker");

        // Click 1: choose a mode. Click 2: find a match.
        await page.GetByText("Face the photo").ClickAsync();
        await page.GetByRole(AriaRole.Button, new() { Name = "Find Match · Easy" }).ClickAsync();

        await Assertions.Expect(page.GetByText("Searching for an opponent…")).ToBeVisibleAsync();
        Assert.EndsWith("#/queue/easy", page.Url, StringComparison.Ordinal);
    }

    [RequiresBrowserFact]
    [Trait("Category", "NFR-U4")]
    public async Task Screens_FitA360PixelPhoneWithoutSidewaysScrolling()
    {
        var (app, url) = await ApiTestApp.StartKestrelAsync(fixture);
        await using var _ = app;
        await GameDataSeeder.SeedAsync(app.Services);
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync();
        var page = await SignedInPageAsync(browser, url, "phoneuser", Phone);

        await AssertFitsAsync(page, "menu");
        await page.GotoAsync($"{url}#/leaderboard/medium");
        await Assertions.Expect(page.GetByRole(AriaRole.Heading, new() { Name = "Leaderboard" })).ToBeVisibleAsync();
        await AssertFitsAsync(page, "leaderboard");
        await page.GotoAsync($"{url}#/profile");
        await Assertions.Expect(page.GetByText("Your profile")).ToBeVisibleAsync();
        await AssertFitsAsync(page, "profile");
    }

    [RequiresBrowserFact]
    [Trait("Category", "NFR-U2")]
    [Trait("Category", "NFR-U3")]
    [Trait("Category", "NFR-U4")]
    [Trait("Category", "NFR-U5")]
    public async Task MatchScreen_ShowsRulesTimeAndMarks_AndTakesKeyboardAnswers()
    {
        var (app, url) = await ApiTestApp.StartKestrelAsync(fixture, FastTimers, services => services
            .AddHttpClient(MatchPhotosController.HttpClientName)
            .ConfigurePrimaryHttpMessageHandler(() => new BrowserTests.FakeImageServer()));
        await using var _ = app;
        await GameDataSeeder.SeedAsync(app.Services);
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync();
        var desktop = await SignedInPageAsync(browser, url, "deskplayer");
        var phone = await SignedInPageAsync(browser, url, "phoneplayer", Phone);

        foreach (var page in new[] { desktop, phone })
        {
            await page.GetByText("Know your rosters").ClickAsync();
            await page.GetByRole(AriaRole.Button, new() { Name = "Find Match · Medium" }).ClickAsync();
        }

        foreach (var page in new[] { desktop, phone })
        {
            await page.WaitForURLAsync("**/#/match/*", new() { Timeout = BrowserTests.Timeout });
        }

        var picker = await WhoPicksAsync(desktop, phone);
        await picker.Locator(".cell.pickable").First.ClickAsync();

        foreach (var page in new[] { desktop, phone })
        {
            await Assertions.Expect(page.Locator(".opt")).ToHaveCountAsync(5, new() { Timeout = BrowserTests.Timeout });

            // NFR-U2: the rules of the mode, the remaining time and both marks are on screen during the question.
            await Assertions.Expect(page.Locator(".mode-rules")).ToContainTextAsync("10 s per question");
            await Assertions.Expect(page.Locator(".mode-rules")).ToContainTextAsync("A wrong answer locks you out");
            await Assertions.Expect(page.GetByRole(AriaRole.Timer)).ToBeVisibleAsync();
            await Assertions.Expect(page.Locator(".players .mark.x")).ToBeVisibleAsync();
            await Assertions.Expect(page.Locator(".players .mark.o")).ToBeVisibleAsync();

            // NFR-U3: X and O differ in shape (the letter itself), not only in colour.
            await Assertions.Expect(page.Locator(".players .mark.x")).ToHaveTextAsync("X");
            await Assertions.Expect(page.Locator(".players .mark.o")).ToHaveTextAsync("O");
            var colours = await page.EvaluateAsync<string[]>(
                "() => ['.players .mark.x', '.players .mark.o'].map(s => getComputedStyle(document.querySelector(s)).color)");
            Assert.NotEqual(colours[0], colours[1]);

            // NFR-U5: every option shows its keyboard key A–E.
            var keys = await page.Locator(".opt .k").AllInnerTextsAsync();
            Assert.Equal(["A", "B", "C", "D", "E"], keys.Select(k => k.Trim()));
        }

        // NFR-U4: the match also fits the 360 px phone.
        await AssertFitsAsync(phone, "match");

        // NFR-U5: answering with the keyboard (key B) on the phone.
        await phone.Keyboard.PressAsync("b");
        await Assertions.Expect(phone.Locator(".banner, .cell.x, .cell.o, .opt.wrong").First)
            .ToBeVisibleAsync(new() { Timeout = BrowserTests.Timeout });
    }

    [RequiresBrowserTheory]
    [Trait("Category", "NFR-U2")]
    [InlineData("Face the photo", "Easy", new[] { "Who is in the photo?", "10 s per question", "A wrong answer locks you out" })]
    [InlineData("Type it out", "Hard", new[] { "Small typos are corrected", "20 s per question", "2 s penalty when wrong" })]
    public async Task MatchScreen_ShowsTheRulesOfItsOwnMode(string card, string mode, string[] rules)
    {
        var (app, url) = await ApiTestApp.StartKestrelAsync(fixture, FastTimers, services => services
            .AddHttpClient(MatchPhotosController.HttpClientName)
            .ConfigurePrimaryHttpMessageHandler(() => new BrowserTests.FakeImageServer()));
        await using var _ = app;
        await GameDataSeeder.SeedAsync(app.Services);
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync();
        var first = await SignedInPageAsync(browser, url, "rulesone");
        var second = await SignedInPageAsync(browser, url, "rulestwo");

        foreach (var page in new[] { first, second })
        {
            await page.GetByText(card).ClickAsync();
            await page.GetByRole(AriaRole.Button, new() { Name = $"Find Match · {mode}" }).ClickAsync();
        }

        foreach (var page in new[] { first, second })
        {
            await page.WaitForURLAsync("**/#/match/*", new() { Timeout = BrowserTests.Timeout });
            foreach (var rule in rules)
            {
                await Assertions.Expect(page.Locator(".mode-rules")).ToContainTextAsync(rule);
            }
        }
    }

    /// <summary>No horizontal scrolling: the page is not wider than the window.</summary>
    private static async Task AssertFitsAsync(IPage page, string screen)
    {
        var widths = await page.EvaluateAsync<int[]>("() => [document.documentElement.scrollWidth, window.innerWidth]");
        Assert.True(widths[0] <= widths[1], $"The {screen} screen is {widths[0]} px wide in a {widths[1]} px window.");
    }
}
