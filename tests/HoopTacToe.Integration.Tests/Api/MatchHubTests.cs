using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using HoopTacToe.Application.Matches;
using HoopTacToe.Domain.Enums;
using HoopTacToe.Integration.Tests.Persistence;
using HoopTacToe.Persistence;
using HoopTacToe.Web.Controllers;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace HoopTacToe.Integration.Tests.Api;

/// <summary>Two real SignalR clients play through matchmaking, a question and a forfeit against SQL Server.</summary>
[Collection(SqlServerCollection.Name)]
public class MatchHubTests(SqlServerFixture fixture)
{
    private static readonly Dictionary<string, string> FastTimers = new()
    {
        ["Game:CountdownSeconds"] = "0",
        ["Game:CoinFlipSeconds"] = "0",
    };

    [Fact]
    [Trait("Category", "NFR-R2")]
    [Trait("Category", "NFR-E2")]
    public async Task TwoPlayers_AreMatched_PlayAQuestion_AndTheLeaverLoses()
    {
        await using var app = await ApiTestApp.StartAsync(fixture, FastTimers, services => services
            .AddHttpClient(MatchPhotosController.HttpClientName)
            .ConfigurePrimaryHttpMessageHandler(() => new FakeImageServer()));
        await GameDataSeeder.SeedAsync(app.Services);
        using var alphaApi = await app.SignedInClientAsync("alpha");
        using var bravoApi = await app.SignedInClientAsync("bravo");
        var ids = new Dictionary<int, string>
        {
            [await GameDataSeeder.UserIdAsync(app.Services, "alpha")] = "alpha",
            [await GameDataSeeder.UserIdAsync(app.Services, "bravo")] = "bravo",
        };
        await using var alpha = await PlayerConnection.ConnectAsync(app, alphaApi.AuthCookie!);
        await using var bravo = await PlayerConnection.ConnectAsync(app, bravoApi.AuthCookie!);

        Assert.Equal(JoinQueueResult.Queued, await alpha.Hub.InvokeAsync<JoinQueueResult>("JoinQueue", DifficultyMode.Easy));
        Assert.Equal(JoinQueueResult.Queued, await bravo.Hub.InvokeAsync<JoinQueueResult>("JoinQueue", DifficultyMode.Easy));

        var state = await alpha.NextAsync("MatchFound");
        var found = state.GetProperty("matchId").GetInt32();
        var photoUrl = state.GetProperty("cells")[4].GetProperty("photo").GetProperty("url").GetString()!;
        Assert.StartsWith($"/api/match-photos/{found}/1/1?k=", photoUrl); // a per-match key: ids repeat after a restore
        await bravo.NextAsync("MatchFound");

        // Photos come through the server; the real address (it can name the player) never reaches the client.
        var photo = await alphaApi.Http.GetAsync(photoUrl);
        Assert.Equal(("image/png", "fake-image"), (photo.Content.Headers.ContentType?.MediaType, await photo.Content.ReadAsStringAsync()));
        using var outsider = await app.SignedInClientAsync("charlie");
        Assert.Equal(HttpStatusCode.NotFound, (await outsider.Http.GetAsync($"/api/match-photos/{found}/1/1")).StatusCode);
        var pick = await alpha.NextAsync("PickRequested");
        var pickerId = pick.GetProperty("pickerUserId").GetInt32();
        var (picker, other) = ids[pickerId] == "alpha" ? (alpha, bravo) : (bravo, alpha);
        var me = await alphaApi.Http.GetFromJsonAsync<JsonElement>("/api/me");
        Assert.Equal(found, me.GetProperty("activeMatchId").GetInt32()); // a reloaded page can rejoin

        Assert.True(await picker.Hub.InvokeAsync<bool>("PickCell", found, pick.GetProperty("questionSeq").GetInt32(), 1, 1));
        var question = await other.NextAsync("QuestionOpened");
        Assert.Equal(4, question.GetProperty("options").GetArrayLength());
        Assert.False(question.GetRawText().Contains("isCorrect", StringComparison.OrdinalIgnoreCase)); // never sent before resolution

        var correct = await CorrectKeyAsync(app, found, 1, 1);
        await picker.Hub.InvokeAsync<bool>("SubmitAnswer", found, question.GetProperty("questionSeq").GetInt32(), correct);
        var claimed = await other.NextAsync("CellClaimed");
        Assert.Equal(ids[pickerId], claimed.GetProperty("claimedByUserName").GetString());

        await other.Hub.InvokeAsync<bool>("LeaveMatch", found);
        var pickerResult = await picker.NextAsync("MatchFinished");
        var otherResult = await other.NextAsync("MatchFinished");
        Assert.Equal(("Win", "Forfeit", 820), (pickerResult.GetProperty("result").GetString(), pickerResult.GetProperty("endReason").GetString(), pickerResult.GetProperty("newRating").GetInt32()));
        Assert.Equal(("Loss", 800), (otherResult.GetProperty("result").GetString(), otherResult.GetProperty("newRating").GetInt32()));

        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<HoopTacToeDbContext>();
        var match = await db.Matches.Include(m => m.Participants).SingleAsync(m => m.Id == found);
        Assert.Equal((MatchStatus.Finished, EndReason.Forfeit), (match.Status, match.EndReason));
        Assert.Equal(AttemptOutcome.Correct, (await db.AnswerAttempts.SingleAsync()).Outcome);
        var rating = await db.Ratings.SingleAsync(r => r.UserId == pickerId && r.Mode == DifficultyMode.Easy);
        Assert.Equal((820, 1), (rating.Points, rating.Wins));
        Assert.False(app.Services.GetRequiredService<IMatchRegistry>().IsInRunningMatch(pickerId));
    }

    [Fact]
    public async Task ServerShutdown_CancelsRunningMatches_AndTellsThePlayers()
    {
        await using var app = await ApiTestApp.StartAsync(fixture, FastTimers);
        await GameDataSeeder.SeedAsync(app.Services);
        using var alphaApi = await app.SignedInClientAsync("alpha");
        using var bravoApi = await app.SignedInClientAsync("bravo");
        await using var alpha = await PlayerConnection.ConnectAsync(app, alphaApi.AuthCookie!);
        await using var bravo = await PlayerConnection.ConnectAsync(app, bravoApi.AuthCookie!);
        await alpha.Hub.InvokeAsync<JoinQueueResult>("JoinQueue", DifficultyMode.Medium);
        await bravo.Hub.InvokeAsync<JoinQueueResult>("JoinQueue", DifficultyMode.Medium);
        await alpha.NextAsync("MatchFound");

        // What the host does when it stops (the test server would close the connections before it).
        var shutdown = app.Services.GetServices<IHostedService>().Single(s => s.GetType().Name == "MatchShutdownService");
        await shutdown.StopAsync(CancellationToken.None);
        var finished = await alpha.NextAsync("MatchFinished");

        Assert.Equal(("Cancelled", "Cancelled", JsonValueKind.Null), (finished.GetProperty("status").GetString(),
            finished.GetProperty("endReason").GetString(), finished.GetProperty("result").ValueKind));
        Assert.Equal(finished.GetProperty("oldRating").GetInt32(), finished.GetProperty("newRating").GetInt32());
    }

    [Fact]
    [Trait("Category", "NFR-R3")]
    public async Task Disconnecting_StartsTheGracePeriod_AndRejoinSyncsTheState()
    {
        await using var app = await ApiTestApp.StartAsync(fixture, FastTimers);
        await GameDataSeeder.SeedAsync(app.Services);
        using var alphaApi = await app.SignedInClientAsync("alpha");
        using var bravoApi = await app.SignedInClientAsync("bravo");
        await using var alpha = await PlayerConnection.ConnectAsync(app, alphaApi.AuthCookie!);
        var bravo = await PlayerConnection.ConnectAsync(app, bravoApi.AuthCookie!);

        await alpha.Hub.InvokeAsync<JoinQueueResult>("JoinQueue", DifficultyMode.Medium);
        await bravo.Hub.InvokeAsync<JoinQueueResult>("JoinQueue", DifficultyMode.Medium);
        var matchId = (await alpha.NextAsync("MatchFound")).GetProperty("matchId").GetInt32();

        await bravo.DisposeAsync(); // the browser tab closes
        Assert.Equal(30, (await alpha.NextAsync("OpponentDisconnected")).GetInt32());

        await using var bravoAgain = await PlayerConnection.ConnectAsync(app, bravoApi.AuthCookie!);
        Assert.True(await bravoAgain.Hub.InvokeAsync<bool>("Rejoin", matchId));
        var sync = await bravoAgain.NextAsync("StateSync");
        Assert.Equal(matchId, sync.GetProperty("matchId").GetInt32());
        await alpha.NextAsync("OpponentReconnected");
    }

    [Fact]
    [Trait("Category", "NFR-R1")]
    public async Task Hub_RequiresSignIn_AndRejectsOtherPlayersMatches()
    {
        await using var app = await ApiTestApp.StartAsync(fixture, FastTimers);
        using var anonymous = app.CreateClient();
        var negotiate = await anonymous.Http.PostAsync("/hubs/match/negotiate?negotiateVersion=1", null);
        Assert.Equal(HttpStatusCode.Unauthorized, negotiate.StatusCode);

        using var api = await app.SignedInClientAsync("alpha");
        await using var hub = await PlayerConnection.ConnectAsync(app, api.AuthCookie!);
        Assert.False(await hub.Hub.InvokeAsync<bool>("PickCell", 12345, 1, 0, 0)); // not this user's match
        Assert.Equal(JoinQueueResult.NoPlayerData, await hub.Hub.InvokeAsync<JoinQueueResult>("JoinQueue", DifficultyMode.Easy));
    }

    [Fact]
    [Trait("Category", "NFR-I3")]
    public async Task TheWebClient_IsServedWithoutSignIn()
    {
        await using var app = await ApiTestApp.StartAsync(fixture);
        using var anonymous = app.CreateClient();

        var index = await anonymous.Http.GetStringAsync("/");
        Assert.Contains("js/app.js", index, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.OK, (await anonymous.Http.GetAsync("/lib/signalr/signalr.min.js")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.Http.GetAsync("/api/me")).StatusCode);
    }

    private static async Task<string> CorrectKeyAsync(ApiTestApp app, int matchId, int row, int col)
    {
        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<HoopTacToeDbContext>();
        var cell = await db.Cells.Include(c => c.Options).SingleAsync(c => c.MatchId == matchId && c.Row == row && c.Col == col);
        return cell.Options.Single(o => o.IsCorrect).OptionKey.ToString();
    }
}
