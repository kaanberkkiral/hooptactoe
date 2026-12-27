using HoopTacToe.Application.Matches;
using HoopTacToe.Domain.Enums;
using HoopTacToe.Integration.Tests.Persistence;
using HoopTacToe.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace HoopTacToe.Integration.Tests.Api;

/// <summary>Match creation and the one-transaction, idempotent result write against SQL Server.</summary>
[Collection(SqlServerCollection.Name)]
public class MatchPersistenceTests(SqlServerFixture fixture)
{
    [Fact]
    [Trait("Category", "NFR-R5")]
    public async Task Create_StoresTheBoard_AndSave_WritesResultAndRatingsOnce()
    {
        await using var app = await ApiTestApp.StartAsync(fixture);
        await GameDataSeeder.SeedAsync(app.Services);
        using var _ = await app.SignedInClientAsync("alpha");
        using var __ = await app.SignedInClientAsync("bravo");
        var alpha = await GameDataSeeder.UserIdAsync(app.Services, "alpha");
        var bravo = await GameDataSeeder.UserIdAsync(app.Services, "bravo");
        await SetRatingAsync(app, alpha, 995);

        var setup = await app.Services.GetRequiredService<MatchFactory>().CreateAsync(alpha, bravo, DifficultyMode.Medium, new Random(1));

        await using (var scope = app.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<HoopTacToeDbContext>();
            var match = await db.Matches.Include(m => m.BoardTeams).Include(m => m.Cells).ThenInclude(c => c.Options).SingleAsync(m => m.Id == setup.MatchId);
            Assert.Equal(MatchStatus.Running, match.Status);
            Assert.Equal(6, match.BoardTeams.Select(b => b.TeamId).Distinct().Count());
            Assert.All(match.Cells, c => Assert.Equal(5, c.Options.Count));
            Assert.Equal(setup.CellIds, match.Cells.OrderBy(c => c.Row).ThenBy(c => c.Col).Select(c => c.Id));
        }

        var winner = setup.X.UserId == alpha ? Mark.X : Mark.O;
        var outcome = new MatchOutcome(
            MatchStatus.Finished, EndReason.Forfeit, winner, null, null,
            Enumerable.Range(0, 9).Select(i => new CellOutcome(i / 3, i % 3, CellState.Unopened, null, null, null, null, null)).ToList(),
            [],
            DateTimeOffset.UtcNow);
        var results = app.Services.GetRequiredService<IMatchResultService>();

        var first = await results.SaveAsync(setup, outcome);
        var second = await results.SaveAsync(setup, outcome);

        Assert.Equal((1015, true), (first[alpha].Points, first[alpha].FloorReached)); // 995 + 20 reaches the floor
        Assert.Equal(800, first[bravo].Points);
        Assert.Empty(second); // already saved: nothing changes

        await using var check = app.Services.CreateAsyncScope();
        var ratings = await check.ServiceProvider.GetRequiredService<HoopTacToeDbContext>().Ratings
            .Where(r => r.Mode == DifficultyMode.Medium).ToDictionaryAsync(r => r.UserId);
        Assert.Equal((1015, 1, true), (ratings[alpha].Points, ratings[alpha].Wins, ratings[alpha].FloorReached));
        Assert.Equal((800, 1, false), (ratings[bravo].Points, ratings[bravo].Losses, ratings[bravo].FloorReached));
    }

    [Fact]
    public async Task RunningMatches_AreCancelledAtStartUp()
    {
        await using var app = await ApiTestApp.StartAsync(fixture);
        await GameDataSeeder.SeedAsync(app.Services);
        using var _ = await app.SignedInClientAsync("alpha");
        using var __ = await app.SignedInClientAsync("bravo");
        var setup = await app.Services.GetRequiredService<MatchFactory>().CreateAsync(
            await GameDataSeeder.UserIdAsync(app.Services, "alpha"), await GameDataSeeder.UserIdAsync(app.Services, "bravo"), DifficultyMode.Hard, new Random(2));

        // A second app instance on the same database is a restart.
        await using var restarted = await ApiTestApp.RestartAsync(app);

        await using var scope = restarted.Services.CreateAsyncScope();
        var match = await scope.ServiceProvider.GetRequiredService<HoopTacToeDbContext>().Matches.SingleAsync(m => m.Id == setup.MatchId);
        Assert.Equal((MatchStatus.Cancelled, EndReason.Cancelled), (match.Status, match.EndReason));
    }

    private static async Task SetRatingAsync(ApiTestApp app, int userId, int points)
    {
        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<HoopTacToeDbContext>();
        (await db.Ratings.SingleAsync(r => r.UserId == userId && r.Mode == DifficultyMode.Medium)).Points = points;
        await db.SaveChangesAsync();
    }
}
