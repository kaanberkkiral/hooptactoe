using HoopTacToe.Application.Abstractions.Identity;
using HoopTacToe.Application.Abstractions.Persistence;
using HoopTacToe.Application.Demo;
using HoopTacToe.Domain.Enums;
using HoopTacToe.Domain.Rules;
using HoopTacToe.Integration.Tests.Persistence;
using HoopTacToe.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace HoopTacToe.Integration.Tests.Api;

/// <summary>The seed-demo command with the demo users shipped in appsettings.json, against SQL Server.</summary>
[Collection(SqlServerCollection.Name)]
public class DemoSeedTests(SqlServerFixture fixture)
{
    private static readonly Dictionary<string, string> Settings = new() { ["DemoSeed:Password"] = "demo-test-password" };

    [Fact]
    public async Task Seed_CreatesTheConfiguredRecords_AndRunsOnlyOnce()
    {
        await using var app = await ApiTestApp.StartAsync(fixture, Settings);
        await GameDataSeeder.SeedAsync(app.Services);
        var seeder = app.Services.GetRequiredService<IDemoSeedService>();
        var options = app.Services.GetRequiredService<IOptions<DemoSeedOptions>>().Value;

        var result = await seeder.SeedAsync();

        var expectedMatches = Enum.GetValues<DifficultyMode>()
            .Sum(mode => options.Users.Sum(u => u.RecordFor(mode).Wins + u.RecordFor(mode).Draws / 2.0));
        Assert.Equal(new DemoSeedResult(DemoSeedStatus.Seeded, options.Users.Count, (int)expectedMatches), result);

        await using (var scope = app.Services.CreateAsyncScope())
        {
            var services = scope.ServiceProvider;
            var accounts = services.GetRequiredService<IUserAccountStore>();
            var ratings = services.GetRequiredService<IRatingRepository>();
            foreach (var user in options.Users)
            {
                var account = await accounts.FindByUserNameAsync(user.UserName);
                Assert.NotNull(account);
                Assert.Equal(user.IsAdmin, await accounts.IsAdminAsync(account.Id));
                foreach (var rating in await ratings.GetForUserAsync(account.Id))
                {
                    var record = user.RecordFor(rating.Mode);
                    Assert.Equal((record.Wins, record.Draws, record.Losses), (rating.Wins, rating.Draws, rating.Losses));
                }
            }

            // The demo shows several ranks on the Medium leaderboard, best first.
            var board = await ratings.GetLeaderboardAsync(DifficultyMode.Medium, 1, 20);
            Assert.Equal("buzzerbeater", board[0].UserName);
            Assert.True(board.Select(r => RankTable.GetRank(r.Points).Tier).Distinct().Count() >= 3);

            var db = services.GetRequiredService<HoopTacToeDbContext>();
            var matches = await db.Matches.Include(m => m.Participants).ToListAsync();
            Assert.All(matches, m => Assert.Equal(MatchStatus.Finished, m.Status));
            Assert.True(matches.Max(m => m.EndedAt) <= DateTimeOffset.UtcNow);
            Assert.Equal(matches.Count, matches.Select(m => m.StartedAt).Distinct().Count());
        }

        Assert.Equal(DemoSeedStatus.AlreadySeeded, (await seeder.SeedAsync()).Status);
    }

    [Fact]
    public async Task Seed_WithoutAPassword_Fails()
    {
        // Empty overrides a password that user-secrets might hold on a developer machine.
        await using var app = await ApiTestApp.StartAsync(fixture, new Dictionary<string, string> { ["DemoSeed:Password"] = "" });
        await GameDataSeeder.SeedAsync(app.Services);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => app.Services.GetRequiredService<IDemoSeedService>().SeedAsync());
        Assert.Contains("DemoSeed:Password", error.Message, StringComparison.Ordinal);
    }
}
