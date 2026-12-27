using HoopTacToe.Application.Abstractions;
using HoopTacToe.Integration.Tests.TestDoubles;
using HoopTacToe.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Testcontainers.MsSql;

namespace HoopTacToe.Integration.Tests.Persistence;

/// <summary>
/// Starts one throw-away SQL Server 2022 container per test run (needs Docker).
/// Every test gets its own migrated database, so tests never see each other's data.
/// </summary>
public sealed class SqlServerFixture : IAsyncLifetime
{
    private readonly MsSqlContainer container = new MsSqlBuilder("mcr.microsoft.com/mssql/server:2022-latest")
        .Build();

    public Task InitializeAsync() => container.StartAsync();

    public Task DisposeAsync() => container.DisposeAsync().AsTask();

    /// <summary>Connection string of a new, empty database name in the container.</summary>
    public string NewConnectionString() => new SqlConnectionStringBuilder(container.GetConnectionString())
    {
        InitialCatalog = $"HoopTacToe_{Guid.NewGuid():N}",
    }.ConnectionString;

    /// <summary>Creates and migrates a new database and returns services wired like the real app.</summary>
    public async Task<TestDatabase> CreateDatabaseAsync()
    {
        var connectionString = NewConnectionString();

        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                [$"ConnectionStrings:{ConnectionStringNames.Default}"] = connectionString,
            })
            .Build();

        var clock = new FakeClock();
        var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton<IConfiguration>(configuration)
            .AddSingleton<IClock>(clock)
            .AddPersistence(configuration)
            .BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });

        await using (var scope = services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<HoopTacToeDbContext>().Database.MigrateAsync();
        }

        return new TestDatabase(services, clock);
    }
}

[CollectionDefinition(Name)]
public sealed class SqlServerCollection : ICollectionFixture<SqlServerFixture>
{
    public const string Name = "SqlServer";
}

/// <summary>A migrated database with the persistence services; create one scope per unit of work.</summary>
public sealed class TestDatabase(ServiceProvider services, FakeClock clock) : IAsyncDisposable
{
    public FakeClock Clock { get; } = clock;

    public AsyncServiceScope CreateScope() => services.CreateAsyncScope();

    public ValueTask DisposeAsync() => services.DisposeAsync();
}
