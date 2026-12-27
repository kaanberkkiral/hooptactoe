using HoopTacToe.Application.Abstractions.Persistence;
using HoopTacToe.Application.Players;
using HoopTacToe.Infrastructure.Import;
using HoopTacToe.Integration.Tests.Persistence;
using HoopTacToe.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace HoopTacToe.Integration.Tests.Import;

[Collection(SqlServerCollection.Name)]
public class DatasetImportTests(SqlServerFixture fixture)
{
    [Fact]
    [Trait("Category", "NFR-K1")]
    public async Task Import_IsIdempotent()
    {
        await using var database = await fixture.CreateDatabaseAsync();

        var first = await ImportAsync(database, TestPaths.FixtureDataset, DatasetReaderTests.FixtureOptions());
        var second = await ImportAsync(database, TestPaths.FixtureDataset, DatasetReaderTests.FixtureOptions());

        Assert.Equal((4, 4, 7), (first.Players, first.PlayersChanged, first.StintsAdded));
        Assert.Equal((4, 0, 0), (second.Players, second.PlayersChanged, second.StintsAdded));

        await using var scope = database.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<HoopTacToeDbContext>();
        Assert.Equal(3, await db.Teams.CountAsync());
        Assert.Equal(4, await db.TeamAliases.CountAsync());
        Assert.Equal(7, await db.PlayerTeams.CountAsync());
        Assert.Equal("OKC", (await scope.ServiceProvider.GetRequiredService<ITeamRepository>().ResolveHistoricalCodeAsync("SEA", 1995))?.Code);
    }

    [RequiresDatasetFact]
    public async Task RealImport_LoadsIndexWithAllPairs()
    {
        await using var database = await fixture.CreateDatabaseAsync();

        var result = await ImportAsync(database, TestPaths.RawDataset, RealDatasetTests.RealOptions());
        var again = await ImportAsync(database, TestPaths.RawDataset, RealDatasetTests.RealOptions());

        Assert.Equal(1241, result.WellKnownPlayers);
        Assert.Equal((0, 0), (again.PlayersChanged, again.StintsAdded));

        await using var scope = database.CreateScope();
        var index = PlayerIndex.Build(
            await scope.ServiceProvider.GetRequiredService<ITeamRepository>().GetFranchisesAsync(),
            await scope.ServiceProvider.GetRequiredService<IPlayerRepository>().GetAllWithFranchisesAsync());

        Assert.Equal(result.Players, index.Players.Count);
        Assert.Equal(435, index.Pairs.Count);
        Assert.All(index.Pairs, p => Assert.True(p.WellKnownCount >= 3));
    }

    private static async Task<Application.Abstractions.Data.DatasetImportResult> ImportAsync(
        TestDatabase database, string folder, DatasetOptions options)
    {
        await using var scope = database.CreateScope();
        var services = scope.ServiceProvider;
        var importer = new DatasetImporter(
            Options.Create(options),
            services.GetRequiredService<IUnitOfWork>(),
            services.GetRequiredService<ITeamRepository>(),
            services.GetRequiredService<IPlayerRepository>(),
            services.GetRequiredService<IPlayerTeamRepository>(),
            NullLogger<DatasetImporter>.Instance);

        return await importer.ImportAsync(folder);
    }
}
