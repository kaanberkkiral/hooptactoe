using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using HoopTacToe.Application.Matches;
using HoopTacToe.Application.Players;
using HoopTacToe.Application.Ratings;
using HoopTacToe.Domain.Entities;
using HoopTacToe.Domain.Enums;
using HoopTacToe.Integration.Tests.Persistence;
using HoopTacToe.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace HoopTacToe.Integration.Tests.Api;

[Collection(SqlServerCollection.Name)]
public class StatsApiTests(SqlServerFixture fixture)
{
    [Fact]
    public async Task Leaderboard_ListsPlayersWithAFinishedMatch_AndTheCallersPosition()
    {
        await using var app = await ApiTestApp.StartAsync(fixture);
        using var alpha = await app.SignedInClientAsync("alpha");
        using var bravo = await app.SignedInClientAsync("bravo");
        using var charlie = await app.SignedInClientAsync("charlie");
        using var rookie = await app.SignedInClientAsync("rookie"); // never played
        await SetHardRatingAsync(app, "alpha", points: 900, wins: 2);
        await SetHardRatingAsync(app, "bravo", points: 900, wins: 5);
        await SetHardRatingAsync(app, "charlie", points: 1020, wins: 1);

        var board = await alpha.Http.GetFromJsonAsync<JsonElement>("/api/leaderboard/hard");
        var rookieView = await rookie.Http.GetFromJsonAsync<JsonElement>("/api/leaderboard/Hard");

        var entries = board.GetProperty("entries").GetProperty("items").EnumerateArray().ToList();
        Assert.Equal(["charlie", "bravo", "alpha"], entries.Select(e => e.GetProperty("userName").GetString()));
        Assert.Equal([1, 2, 3], entries.Select(e => e.GetProperty("position").GetInt32()));
        Assert.Equal("Starter", entries[0].GetProperty("rating").GetProperty("rank").GetString());
        Assert.Equal(3, board.GetProperty("me").GetProperty("position").GetInt32());
        Assert.Equal(JsonValueKind.Null, rookieView.GetProperty("me").ValueKind);
    }

    [Fact]
    public async Task RatingRules_ComeFromConfiguration()
    {
        await using var app = await ApiTestApp.StartAsync(fixture);
        using var client = await app.SignedInClientAsync("kaanbk");

        var rules = await client.Http.GetFromJsonAsync<JsonElement>("/api/rules/rating");

        var options = app.Services.GetRequiredService<IOptions<RatingOptions>>().Value;
        Assert.Equal(options.WinPoints, rules.GetProperty("winPoints").GetInt32());
        Assert.Equal(options.DrawPoints, rules.GetProperty("drawPoints").GetInt32());
        Assert.Equal(options.LossPoints, rules.GetProperty("lossPoints").GetInt32());
        Assert.Equal(options.Threshold, rules.GetProperty("threshold").GetInt32());
    }

    [Fact]
    public async Task Leaderboard_RejectsUnknownModesAndPages()
    {
        await using var app = await ApiTestApp.StartAsync(fixture);
        using var client = await app.SignedInClientAsync("kaanbk");

        Assert.Equal(HttpStatusCode.BadRequest, (await client.Http.GetAsync("/api/leaderboard/9")).StatusCode); // undefined value
        Assert.Equal(HttpStatusCode.BadRequest, (await client.Http.GetAsync("/api/leaderboard/expert")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.Http.GetAsync("/api/leaderboard/easy?page=0")).StatusCode);
    }

    [Fact]
    public async Task History_ShowsMatches_AndDeletedOpponentsAnonymously()
    {
        await using var app = await ApiTestApp.StartAsync(fixture);
        using var kaan = await app.SignedInClientAsync("kaanbk");
        using var mert = await app.SignedInClientAsync("mert");
        await AddFinishedMatchAsync(app, winner: "kaanbk", loser: "mert");

        var before = await kaan.Http.GetFromJsonAsync<JsonElement>("/api/profile/kaanbk/matches");
        Assert.Equal(HttpStatusCode.NoContent, (await mert.Http.DeleteAsync("/api/me")).StatusCode);
        var after = await kaan.Http.GetFromJsonAsync<JsonElement>("/api/profile/KaanBK/matches?page=1");

        var match = before.GetProperty("items").EnumerateArray().Single();
        Assert.Equal(("mert", "Win", "X", 820), (match.GetProperty("opponentName").GetString(), match.GetProperty("result").GetString(),
            match.GetProperty("mark").GetString(), match.GetProperty("ratingAfter").GetInt32()));
        Assert.Equal("Deleted player", after.GetProperty("items")[0].GetProperty("opponentName").GetString());
        Assert.Equal(HttpStatusCode.NotFound, (await kaan.Http.GetAsync("/api/profile/mert/matches")).StatusCode);
    }

    [Fact]
    public async Task PlayerSearch_IsOnlyForPlayersInAHardMatch()
    {
        await using var app = await ApiTestApp.StartAsync(fixture);
        using var client = await app.SignedInClientAsync("kaanbk");

        Assert.Equal(HttpStatusCode.Forbidden, (await client.Http.GetAsync("/api/players/search?q=leb")).StatusCode);
    }

    [Fact]
    public async Task PlayerSearch_SuggestsNames_ForSignedInUsersOnly()
    {
        await using var app = await ApiTestApp.StartAsync(fixture, testServices: s => s.AddSingleton<IActiveMatchLookup>(new EveryoneInAMatch()));
        await using (var scope = app.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<HoopTacToeDbContext>();
            var team = DbContextTests.NewTeam("LAL");
            db.Teams.Add(team);
            db.Players.AddRange(
                NbaDataRepositoryTests.NewPlayer("jamesle01", "LeBron James"),
                NbaDataRepositoryTests.NewPlayer("birdla01", "Larry Bird"));
            await db.SaveChangesAsync();
            foreach (var player in await db.Players.ToListAsync())
            {
                db.PlayerTeams.Add(new PlayerTeam { PlayerId = player.Id, TeamId = team.Id, FromSeason = 2000, ToSeason = 2001 });
            }

            await db.SaveChangesAsync();
        }

        await app.Services.GetRequiredService<IPlayerIndexProvider>().ReloadAsync();
        using var client = await app.SignedInClientAsync("kaanbk");
        using var anonymous = app.CreateClient();

        var suggestions = await client.Http.GetFromJsonAsync<JsonElement>("/api/players/search?q=leb");

        Assert.Equal("LeBron James", suggestions.EnumerateArray().Single().GetProperty("fullName").GetString());
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.Http.GetAsync("/api/players/search?q=leb")).StatusCode);
    }

    private static async Task SetHardRatingAsync(ApiTestApp app, string userName, int points, int wins)
    {
        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<HoopTacToeDbContext>();
        var userId = await db.Users.Where(u => u.UserName == userName).Select(u => u.Id).SingleAsync();
        var rating = await db.Ratings.SingleAsync(r => r.UserId == userId && r.Mode == DifficultyMode.Hard);
        rating.Points = points;
        rating.Wins = wins;
        await db.SaveChangesAsync();
    }

    private static async Task AddFinishedMatchAsync(ApiTestApp app, string winner, string loser)
    {
        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<HoopTacToeDbContext>();
        var ids = await db.Users.Where(u => u.UserName == winner || u.UserName == loser).ToDictionaryAsync(u => u.UserName!, u => u.Id);

        db.Matches.Add(new Match
        {
            Mode = DifficultyMode.Medium,
            Status = MatchStatus.Finished,
            EndReason = EndReason.Line,
            StartedAt = DateTimeOffset.UtcNow.AddMinutes(-5),
            EndedAt = DateTimeOffset.UtcNow,
            Participants =
            [
                new MatchParticipant { UserId = ids[winner], Mark = Mark.X, Result = MatchResult.Win, RatingBefore = 800, RatingAfter = 820 },
                new MatchParticipant { UserId = ids[loser], Mark = Mark.O, Result = MatchResult.Loss, RatingBefore = 800, RatingAfter = 800 },
            ],
        });
        await db.SaveChangesAsync();
    }

    private sealed class EveryoneInAMatch : IActiveMatchLookup
    {
        public bool IsInRunningMatch(int userId, DifficultyMode? mode = null) => true;

        public int? GetMatchId(int userId) => null;
    }
}
