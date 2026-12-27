using HoopTacToe.Application.Abstractions.Persistence;
using HoopTacToe.Domain.Entities;
using HoopTacToe.Domain.Enums;
using HoopTacToe.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace HoopTacToe.Integration.Tests.Persistence;

[Collection(SqlServerCollection.Name)]
public class NbaDataRepositoryTests(SqlServerFixture fixture)
{
    [Fact]
    public async Task PlayerUpsert_InsertsUpdatesAndRestores()
    {
        await using var database = await fixture.CreateDatabaseAsync();

        await using (var scope = database.CreateScope())
        {
            var players = scope.ServiceProvider.GetRequiredService<IPlayerRepository>();
            var added = await players.UpsertManyAsync([NewPlayer("jamesle01", "LeBron James"), NewPlayer("paytoga01", "Gary Payton")]);
            await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync();
            Assert.Equal(2, added);
        }

        await using (var scope = database.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<HoopTacToeDbContext>();
            db.Players.Remove(await db.Players.SingleAsync(p => p.BbrefId == "paytoga01"));
            await db.SaveChangesAsync();
        }

        await using (var scope = database.CreateScope())
        {
            var players = scope.ServiceProvider.GetRequiredService<IPlayerRepository>();
            var changed = await players.UpsertManyAsync(
            [
                NewPlayer("jamesle01", "LeBron James", careerGames: 1562), // updated
                NewPlayer("paytoga01", "Gary Payton"), // restored from soft delete
            ]);
            await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync();
            Assert.Equal(2, changed);
        }

        await using (var scope = database.CreateScope())
        {
            var players = scope.ServiceProvider.GetRequiredService<IPlayerRepository>();
            var unchanged = await players.UpsertManyAsync([NewPlayer("paytoga01", "Gary Payton")]);
            Assert.Equal(0, unchanged);

            var all = await players.GetAllWithFranchisesAsync();
            Assert.Equal(2, all.Count);
            Assert.Equal(1562, all.Single(p => p.BbrefId == "jamesle01").CareerGames);
        }
    }

    [Fact]
    public async Task GetWellKnownWithPhoto_ReturnsOnlyWellKnownPlayersWithPhoto()
    {
        await using var database = await fixture.CreateDatabaseAsync();
        await using var scope = database.CreateScope();
        var players = scope.ServiceProvider.GetRequiredService<IPlayerRepository>();

        await players.UpsertManyAsync(
        [
            NewPlayer("star01", "Star With Photo", wellKnown: true, photo: true),
            NewPlayer("star02", "Star Without Photo", wellKnown: true, photo: false),
            NewPlayer("bench01", "Bench With Photo", wellKnown: false, photo: true),
        ]);
        await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync();

        var result = await players.GetWellKnownWithPhotoAsync();

        Assert.Equal("star01", Assert.Single(result).BbrefId);
    }

    [Fact]
    public async Task PlayerTeamUpsert_MergesStints_AndPairQueryFindsPlayersOfBothTeams()
    {
        await using var database = await fixture.CreateDatabaseAsync();
        int lebron, garnett, cle, mia, lal, min;

        await using (var scope = database.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<HoopTacToeDbContext>();
            var teams = new[] { "CLE", "MIA", "LAL", "MIN" }.Select(DbContextTests.NewTeam).ToArray();
            db.Teams.AddRange(teams);
            db.Players.AddRange(NewPlayer("jamesle01", "LeBron James"), NewPlayer("garneke01", "Kevin Garnett"));
            await db.SaveChangesAsync();

            (cle, mia, lal, min) = (teams[0].Id, teams[1].Id, teams[2].Id, teams[3].Id);
            lebron = (await db.Players.SingleAsync(p => p.BbrefId == "jamesle01")).Id;
            garnett = (await db.Players.SingleAsync(p => p.BbrefId == "garneke01")).Id;
        }

        await using (var scope = database.CreateScope())
        {
            var stints = scope.ServiceProvider.GetRequiredService<IPlayerTeamRepository>();
            var added = await stints.UpsertManyAsync(
            [
                Stint(lebron, cle, 2004, 2010),
                Stint(lebron, mia, 2011, 2014),
                Stint(lebron, cle, 2015, 2018), // second Cleveland stint merges into one row
                Stint(garnett, min, 1996, 2007),
            ]);
            await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync();
            Assert.Equal(3, added);
        }

        await using (var scope = database.CreateScope())
        {
            var stints = scope.ServiceProvider.GetRequiredService<IPlayerTeamRepository>();
            var added = await stints.UpsertManyAsync([Stint(lebron, lal, 2019, 2026), Stint(lebron, cle, 2004, 2018)]);
            await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync();
            Assert.Equal(1, added);

            var cleveland = await scope.ServiceProvider.GetRequiredService<HoopTacToeDbContext>().PlayerTeams
                .SingleAsync(pt => pt.PlayerId == lebron && pt.TeamId == cle);
            Assert.Equal((2004, 2018), (cleveland.FromSeason, cleveland.ToSeason));

            Assert.Equal(lebron, Assert.Single(await stints.GetPlayersForPairAsync(cle, lal)).Id);
            Assert.Empty(await stints.GetPlayersForPairAsync(mia, min));
        }
    }

    [Fact]
    public async Task ResolveHistoricalCode_UsesSeasonRange()
    {
        await using var database = await fixture.CreateDatabaseAsync();
        await using var scope = database.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<HoopTacToeDbContext>();

        var okc = DbContextTests.NewTeam("OKC");
        okc.Aliases.Add(new TeamAlias { BbrefCode = "SEA", HistoricalName = "Seattle SuperSonics", FromSeason = 1968, ToSeason = 2008 });
        okc.Aliases.Add(new TeamAlias { BbrefCode = "OKC", HistoricalName = "Oklahoma City Thunder" });
        db.Teams.Add(okc);
        await db.SaveChangesAsync();

        var teams = scope.ServiceProvider.GetRequiredService<ITeamRepository>();

        Assert.Equal("OKC", (await teams.ResolveHistoricalCodeAsync("SEA", 1996))?.Code);
        Assert.Null(await teams.ResolveHistoricalCodeAsync("SEA", 2009));
        Assert.Equal("OKC", (await teams.ResolveHistoricalCodeAsync("OKC", 2024))?.Code);
        Assert.Null(await teams.ResolveHistoricalCodeAsync("AND", 1950));
        Assert.Equal(["OKC"], (await teams.GetFranchisesAsync()).Select(t => t.Code));
    }

    [Fact]
    public async Task SyncLogs_LatestFirst()
    {
        await using var database = await fixture.CreateDatabaseAsync();
        await using var scope = database.CreateScope();
        var logs = scope.ServiceProvider.GetRequiredService<ISyncLogRepository>();
        var start = database.Clock.UtcNow;

        for (var day = 0; day < 3; day++)
        {
            await logs.AddAsync(new SyncLog { StartedAt = start.AddDays(day), Trigger = SyncTrigger.Scheduled, Status = SyncStatus.Succeeded });
        }

        await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync();

        var latest = await logs.GetLatestAsync(2);

        Assert.Equal([start.AddDays(2), start.AddDays(1)], latest.Select(l => l.StartedAt));
    }

    internal static Player NewPlayer(string bbrefId, string name, int careerGames = 500, bool wellKnown = true, bool photo = true) => new()
    {
        BbrefId = bbrefId,
        FullName = name,
        NormalizedName = name.ToLowerInvariant(),
        PhotoUrl = photo ? $"https://cdn.example.test/{bbrefId}.png" : null,
        FromYear = 2000,
        ToYear = 2010,
        CareerGames = careerGames,
        IsAllStar = wellKnown,
        IsWellKnown = wellKnown,
    };

    private static PlayerTeam Stint(int playerId, int teamId, int from, int to) =>
        new() { PlayerId = playerId, TeamId = teamId, FromSeason = from, ToSeason = to };
}
