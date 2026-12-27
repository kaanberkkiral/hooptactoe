using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using HoopTacToe.Application.Matches;
using HoopTacToe.Domain.Enums;
using HoopTacToe.Infrastructure.NbaData;
using HoopTacToe.Integration.Tests.Persistence;
using HoopTacToe.Persistence;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace HoopTacToe.Integration.Tests.Api;

/// <summary>An administrator bans an account: it is deleted and its e-mail address stays blocked.</summary>
[Collection(SqlServerCollection.Name)]
public class BanApiTests(SqlServerFixture fixture)
{
    [Fact]
    public async Task Ban_DuringAMatch_ForfeitsItAndDeletesTheAccount()
    {
        await using var app = await ApiTestApp.StartAsync(fixture, new Dictionary<string, string>
        {
            ["Game:CountdownSeconds"] = "0",
            ["Game:CoinFlipSeconds"] = "0",
        });
        await GameDataSeeder.SeedAsync(app.Services);
        using var admin = await AdminAsync(app);
        using var cheaterApi = await app.SignedInClientAsync("cheater");
        using var rivalApi = await app.SignedInClientAsync("rival");
        var cheaterId = await GameDataSeeder.UserIdAsync(app.Services, "cheater");
        var rivalId = await GameDataSeeder.UserIdAsync(app.Services, "rival");
        await using var cheater = await PlayerConnection.ConnectAsync(app, cheaterApi.AuthCookie!);
        await using var rival = await PlayerConnection.ConnectAsync(app, rivalApi.AuthCookie!);
        var closed = new TaskCompletionSource();
        cheater.Hub.Closed += _ => { closed.TrySetResult(); return Task.CompletedTask; };
        await cheater.Hub.InvokeAsync<JoinQueueResult>("JoinQueue", DifficultyMode.Easy);
        await rival.Hub.InvokeAsync<JoinQueueResult>("JoinQueue", DifficultyMode.Easy);
        await rival.NextAsync("PickRequested");

        Assert.Equal(HttpStatusCode.NoContent, (await BanAsync(admin, "cheater", "Insults")).StatusCode);

        // The opponent gets a normal win; the banned player is disconnected at once.
        var result = await rival.NextAsync("MatchFinished");
        Assert.Equal(("Win", 820), (result.GetProperty("result").GetString(), result.GetProperty("newRating").GetInt32()));
        await closed.Task.WaitAsync(TimeSpan.FromSeconds(20));

        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<HoopTacToeDbContext>();
        var user = await db.Users.SingleAsync(u => u.Id == cheaterId);
        Assert.Equal(($"deleted-{cheaterId}", null, null, false), (user.UserName, user.Email, user.PasswordHash, user.IsActive));
        Assert.False(await db.Ratings.AnyAsync(r => r.UserId == cheaterId));
        Assert.Equal(820, (await db.Ratings.SingleAsync(r => r.UserId == rivalId && r.Mode == DifficultyMode.Easy)).Points);
        Assert.Equal(MatchStatus.Finished, (await db.Matches.SingleAsync()).Status);
        var ban = await db.Bans.SingleAsync();
        Assert.DoesNotContain("cheater@", ban.EmailHash, StringComparison.OrdinalIgnoreCase);

        // Neither the old cookie, the login, a new account nor a password reset brings the user back.
        Assert.Equal(HttpStatusCode.NotFound, (await cheaterApi.Http.GetAsync("/api/me")).StatusCode);
        await Assert.ThrowsAnyAsync<Exception>(async () =>
        {
            await using var again = await PlayerConnection.ConnectAsync(app, cheaterApi.AuthCookie!);
            await again.Hub.InvokeAsync<JoinQueueResult>("JoinQueue", DifficultyMode.Easy);
        });
        using var visitor = app.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await visitor.LoginAsync("cheater@example.com", "password1")).StatusCode);
        var register = await visitor.RegisterAsync("newname", email: "Cheater@Example.com");
        Assert.Equal(HttpStatusCode.BadRequest, register.StatusCode);
        Assert.True((await register.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errors").TryGetProperty("email", out _));
        await visitor.Http.PostAsJsonAsync("/api/auth/password/forgot", new { email = "cheater@example.com" });
        Assert.Empty(app.Mails.Sent);
        Assert.True((await visitor.RegisterAsync("newname", email: "someone-else@example.com")).IsSuccessStatusCode);
    }

    [Fact]
    public async Task UsersAndBans_AreListedForAdminsOnly_AndAdminsCannotBeBanned()
    {
        await using var app = await ApiTestApp.StartAsync(fixture);
        using var admin = await AdminAsync(app);
        using var player = await app.SignedInClientAsync("player");
        using var other = await app.SignedInClientAsync("second");

        foreach (var path in new[] { "/api/admin/users", "/api/admin/bans" })
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await player.Http.GetAsync(path)).StatusCode);
        }

        Assert.Equal(HttpStatusCode.Forbidden, (await BanAsync(player, "second")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await BanAsync(admin, "boss")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await BanAsync(admin, "nobody")).StatusCode);

        var all = (await admin.Http.GetFromJsonAsync<JsonElement>("/api/admin/users")).GetProperty("items");
        Assert.Equal(["boss", "player", "second"], all.EnumerateArray().Select(u => u.GetProperty("userName").GetString()));
        Assert.Equal([true, false, false], all.EnumerateArray().Select(u => u.GetProperty("isAdmin").GetBoolean()));

        Assert.Equal(HttpStatusCode.NoContent, (await BanAsync(admin, "SECOND", "Cheating")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await BanAsync(admin, "second")).StatusCode);
        var found = (await admin.Http.GetFromJsonAsync<JsonElement>("/api/admin/users?q=second@")).GetProperty("items");
        Assert.Equal(0, found.GetArrayLength());
        var ban = (await admin.Http.GetFromJsonAsync<JsonElement>("/api/admin/bans")).EnumerateArray().Single();
        Assert.Equal(
            ("second", "Cheating", "boss"),
            (ban.GetProperty("userName").GetString(), ban.GetProperty("reason").GetString(), ban.GetProperty("bannedBy").GetString()));
        Assert.False(ban.TryGetProperty("emailHash", out _));
    }

    private static async Task<ApiClient> AdminAsync(ApiTestApp app)
    {
        var admin = await app.SignedInClientAsync("boss");
        Assert.True(await NbaDataCommands.MakeAdminAsync(app.Services, "boss"));
        await admin.LoginAsync("boss", "password1"); // a new cookie carries the role at once
        return admin;
    }

    private static Task<HttpResponseMessage> BanAsync(ApiClient client, string userName, string? reason = null) =>
        client.Http.PostAsJsonAsync("/api/admin/bans", new { userName, reason });
}
