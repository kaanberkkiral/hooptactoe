// Screenshots for the thesis and poster (ROADMAP M9). Signs in as the seed-demo users and saves every screen as a
// desktop (1440×900) and a phone (390×844) PNG. The match screens are played by player_one (desktop) and player_two
// (phone), who forfeit at the end of each match: run it against a database you can reset (restore the demo package).
//
// The password reset screens need the e-mails the Development server writes to its pickup folder (--mail).
//
// Usage (server running with the demo data, Chromium installed for Playwright once):
//   $env:DemoSeed__Password = '<demo password>'
//   dotnet run --project tools/screenshots -- --url https://localhost:7154 --out docs/screenshots --mail src/HoopTacToe.Web/mail
using Microsoft.Playwright;

var url = Option("--url") ?? "https://localhost:7154";
var output = Directory.CreateDirectory(Option("--out") ?? "docs/screenshots").FullName;
var mail = Directory.CreateDirectory(Option("--mail") ?? "src/HoopTacToe.Web/mail").FullName;
var password = Environment.GetEnvironmentVariable("DemoSeed__Password")
    ?? throw new InvalidOperationException("Set DemoSeed__Password to the demo users' password.");
const float Timeout = 30_000;

using var playwright = await Playwright.CreateAsync();
await using var browser = await playwright.Chromium.LaunchAsync();
// Reduced motion switches the page-entry and backdrop animations off, so no shot catches a screen half faded in.
var desktop = new BrowserNewContextOptions { ViewportSize = new() { Width = 1440, Height = 900 }, IgnoreHTTPSErrors = true, ReducedMotion = ReducedMotion.Reduce };
var phone = new BrowserNewContextOptions
{
    ViewportSize = new() { Width = 390, Height = 844 }, DeviceScaleFactor = 2, IsMobile = true, HasTouch = true, IgnoreHTTPSErrors = true,
    ReducedMotion = ReducedMotion.Reduce,
};

// Screens of one user: login, menu, leaderboard, profile, admin.
foreach (var (size, options) in new[] { ("desktop", desktop), ("phone", phone) })
{
    var page = await NewPageAsync(options);
    await page.GotoAsync($"{url}/#/login");
    await page.Locator("input[name=userNameOrEmail]").WaitForAsync();
    await SaveAsync(page, $"01-login-{size}");
    await page.GotoAsync($"{url}/#/register");
    await page.Locator("input[name=confirmPassword]").WaitForAsync();
    await SaveAsync(page, $"02-register-{size}");

    // Forgotten password: the request form, the confirmation, and the new-password form opened from the e-mailed link.
    await page.GotoAsync($"{url}/#/forgot-password");
    await page.Locator("input[name=email]").WaitForAsync();
    await SaveAsync(page, $"11-forgot-password-{size}");
    var requested = DateTime.UtcNow;
    await page.Locator("input[name=email]").FillAsync("player_two@demo.hooptactoe.test");
    await page.GetByRole(AriaRole.Button, new() { Name = "Send reset link" }).ClickAsync();
    await page.GetByText("Open it within 5 minutes.").WaitForAsync();
    await SaveAsync(page, $"11-forgot-password-sent-{size}");
    var link = await ResetLinkAsync(requested);
    await page.GotoAsync($"{url}/#/reset-password/{link}");
    await page.GetByRole(AriaRole.Heading, new() { Name = "Choose a new password" }).WaitForAsync();
    await SaveAsync(page, $"12-new-password-{size}");

    await SignInAsync(page, "demo_admin");
    await page.GetByText("Face the photo").WaitForAsync();
    await SaveAsync(page, $"03-menu-{size}");

    await page.GotoAsync($"{url}/#/leaderboard/medium");
    await page.GetByText("buzzerbeater").WaitForAsync();
    await SaveAsync(page, $"04-leaderboard-{size}");

    await page.GotoAsync($"{url}/#/profile/buzzerbeater");
    await page.Locator(".profile table").WaitForAsync(); // the match history has loaded
    await SaveAsync(page, $"05-profile-{size}");

    await page.GotoAsync($"{url}/#/admin");
    // Users, bans and the sync log load separately: wait until all three tables (or their "none" notes) are there.
    await Assertions.Expect(page.Locator(".table-wrap table, .table-wrap .loading")).ToHaveCountAsync(3);
    await SaveAsync(page, $"06-admin-{size}", fullPage: true);

    // The ban dialog for a user (cancelled, so the demo data stays as it is).
    await page.GetByRole(AriaRole.Searchbox).FillAsync("buzzer");
    await page.GetByRole(AriaRole.Button, new() { Name = "Ban buzzerbeater" }).ClickAsync();
    await page.GetByRole(AriaRole.Dialog).WaitForAsync();
    await SaveAsync(page, $"13-admin-ban-{size}");
    await page.Keyboard.PressAsync("Escape");
    await page.Context.CloseAsync();
}

// A match in every mode: queue, board, question (both sizes), result.
var one = await NewPageAsync(desktop);
var two = await NewPageAsync(phone);
await SignInAsync(one, "player_one");
await SignInAsync(two, "player_two");
foreach (var (mode, title, number) in new[] { ("Easy", "Face the photo", 7), ("Medium", "Know your rosters", 8), ("Hard", "Type it out", 9) })
{
    foreach (var page in new[] { one, two })
    {
        await page.GotoAsync($"{url}/#/menu");
        await page.GetByText(title).ClickAsync();
        await page.GetByRole(AriaRole.Button, new() { Name = $"Find Match · {mode}" }).ClickAsync();
        if (page == one && mode == "Easy")
        {
            await page.WaitForURLAsync("**/#/queue/*");
            await page.WaitForTimeoutAsync(1500);
            await SaveAsync(page, "07-queue-desktop");
        }
    }

    var picker = await WhoPicksAsync(one, two);
    await SettleAsync(one, two);
    await SaveAsync(one, $"{number:00}-{mode.ToLowerInvariant()}-board-desktop");
    await SaveAsync(two, $"{number:00}-{mode.ToLowerInvariant()}-board-phone");

    await picker.Locator(".cell.pickable").Nth(4).ClickAsync();
    if (mode == "Hard")
    {
        await picker.GetByLabel("Your answer").FillAsync("Kevin");
        await picker.Locator(".suggest li").First.WaitForAsync(new() { Timeout = Timeout });
    }
    else
    {
        await Task.WhenAll(one.Locator(".opt").First.WaitForAsync(), two.Locator(".opt").First.WaitForAsync());
    }

    await one.WaitForTimeoutAsync(800);
    await SaveAsync(one, $"{number:00}-{mode.ToLowerInvariant()}-question-desktop");
    await SaveAsync(two, $"{number:00}-{mode.ToLowerInvariant()}-question-phone");

    // player_two leaves; both see the result screen.
    await two.GetByRole(AriaRole.Button, new() { Name = "Leave match" }).ClickAsync();
    await two.GetByRole(AriaRole.Dialog).GetByRole(AriaRole.Button, new() { Name = "Leave match" }).ClickAsync();
    await one.GetByText("YOU WIN").WaitForAsync(new() { Timeout = Timeout });
    if (mode == "Medium")
    {
        await one.WaitForTimeoutAsync(800);
        await SaveAsync(one, "10-result-desktop");
        await two.GetByText("YOU LOSE").WaitForAsync(new() { Timeout = Timeout });
        await SaveAsync(two, "10-result-phone");
    }
}

Console.WriteLine($"Screenshots saved to {output}");
return;

string? Option(string name)
{
    var at = Array.IndexOf(args, name);
    return at >= 0 && at + 1 < args.Length ? args[at + 1] : null;
}

async Task<IPage> NewPageAsync(BrowserNewContextOptions options)
{
    var context = await browser.NewContextAsync(options);
    context.SetDefaultTimeout(Timeout);
    var page = await context.NewPageAsync();

    // A failed grid photo shows the placeholder; say so, since the screenshot may not be what was wanted.
    page.Response += (_, response) =>
    {
        if (response.Url.Contains("/api/match-photos/", StringComparison.Ordinal) && response.Status != 200)
        {
            Console.WriteLine($"  warning: {response.Url} answered {response.Status}");
        }
    };
    return page;
}

async Task SignInAsync(IPage page, string userName)
{
    await page.GotoAsync($"{url}/#/login");
    await page.Locator("input[name=userNameOrEmail]").FillAsync(userName);
    await page.Locator("input[name=password]").FillAsync(password);
    await page.GetByRole(AriaRole.Button, new() { Name = "Log in" }).ClickAsync();
    await page.GetByText($"Ready for a match, {userName}?").WaitForAsync();
}

async Task SaveAsync(IPage page, string name, bool fullPage = false)
{
    await page.ScreenshotAsync(new() { Path = Path.Combine(output, $"{name}.png"), FullPage = fullPage });
    Console.WriteLine($"  {name}.png");
}

// Photos and the coin animation need a moment after the first pick becomes possible.
async Task SettleAsync(params IPage[] pages)
{
    foreach (var page in pages)
    {
        await page.WaitForFunctionAsync("() => [...document.querySelectorAll('.cell img')].every(i => i.complete)");
    }

    await pages[0].WaitForTimeoutAsync(800);
}

async Task<IPage> WhoPicksAsync(IPage first, IPage second)
{
    var until = DateTime.UtcNow.AddMilliseconds(Timeout * 2);
    while (DateTime.UtcNow < until)
    {
        foreach (var page in new[] { first, second })
        {
            if (await page.Locator(".cell.pickable").CountAsync() > 0)
            {
                return page;
            }
        }

        await first.WaitForTimeoutAsync(200);
    }

    throw new TimeoutException("Nobody was asked to pick a cell.");
}

// The reset link ("{userId}/{token}") of the newest e-mail written after `since`; the mail is sent by a background queue.
async Task<string> ResetLinkAsync(DateTime since)
{
    for (var attempt = 0; attempt < 50; attempt++)
    {
        var file = new DirectoryInfo(mail).GetFiles("*.eml").Where(f => f.LastWriteTimeUtc >= since.AddSeconds(-1))
            .OrderByDescending(f => f.LastWriteTimeUtc).FirstOrDefault();
        if (file is not null)
        {
            // Quoted-printable bodies wrap long lines with "=" and encode "=" as "=3D".
            var text = File.ReadAllText(file.FullName).Replace("=\r\n", "").Replace("=\n", "").Replace("=3D", "=");
            var match = System.Text.RegularExpressions.Regex.Match(text, @"#/reset-password/(\d+/[\w-]+)");
            if (match.Success)
            {
                return match.Groups[1].Value;
            }
        }

        await Task.Delay(200);
    }

    throw new InvalidOperationException($"No reset e-mail appeared in {mail}.");
}
