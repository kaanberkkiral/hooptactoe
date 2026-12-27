using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using HoopTacToe.Application.Abstractions.Data;
using HoopTacToe.Application.Players;
using HoopTacToe.Application.Sync;
using HoopTacToe.Domain.Enums;
using HoopTacToe.Infrastructure.NbaData;
using HoopTacToe.Integration.Tests.Api;
using HoopTacToe.Integration.Tests.Persistence;
using HoopTacToe.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace HoopTacToe.Integration.Tests.Sync;

/// <summary>
/// The current-season sync against SQL Server with a fake data source. GameDataSeeder players last played in 2010,
/// so the synced season is 2011 here.
/// </summary>
[Collection(SqlServerCollection.Name)]
public class DataSyncTests(SqlServerFixture fixture)
{
    private readonly FakeSource source = new();

    [Fact]
    public async Task Sync_AddsStintsAndNewPlayers_LogsTheRun_AndReloadsTheIndex()
    {
        await using var app = await StartAsync();
        source.Roster = new SourceRoster("bdl", false,
        [
            new SourcePlayer("1", "Pair", "Player 0 1 0", "T8", null, 2000),   // played for T1 + T2, now T8
            new SourcePlayer("2", "Star", "Of 0 0", "T1", null, 2000),         // same team: nothing
            new SourcePlayer("3", "Fresh", "Rookie", "T3", null, 2010),        // recent draftee: new player
            new SourcePlayer("4", "Old", "Unknown", "T3", null, 1990),         // not in the data, old: skipped
        ]);
        var sync = app.Services.GetRequiredService<IDataSyncService>();
        var pairsBefore = app.Services.GetRequiredService<IPlayerIndexProvider>().Current.GetPair(Team(app, "T1"), Team(app, "T8"))!.PlayerIds.Count;

        var first = await sync.SynchronizeAsync(SyncTrigger.Manual);
        var second = await sync.SynchronizeAsync(SyncTrigger.Scheduled);

        Assert.Equal((SyncStatus.Succeeded, 2, 2), (first!.Status, first.PlayersUpdated, first.StintsAdded));
        Assert.Equal((SyncStatus.Succeeded, 0), (second!.Status, second.StintsAdded)); // nothing new the second time

        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<HoopTacToeDbContext>();
        var rookie = await db.Players.Include(p => p.PlayerTeams).SingleAsync(p => p.BbrefId == "bdl-3");
        Assert.Equal(("Fresh Rookie", false, 2011), (rookie.FullName, rookie.IsWellKnown, rookie.ToYear));
        var traded = await db.Players.Include(p => p.PlayerTeams).SingleAsync(p => p.BbrefId == "p010");
        Assert.Contains(traded.PlayerTeams, pt => pt.TeamId == Team(app, "T8") && pt.FromSeason == 2011);
        Assert.Equal(2011, traded.ToYear);

        var logs = await db.SyncLogs.OrderBy(l => l.Id).ToListAsync();
        Assert.Equal([(SyncTrigger.Manual, SyncStatus.Succeeded), (SyncTrigger.Scheduled, SyncStatus.Succeeded)], logs.Select(l => (l.Trigger, l.Status)));
        Assert.All(logs, l => Assert.NotNull(l.FinishedAt));

        // The new answer is valid for new matches right away.
        var index = app.Services.GetRequiredService<IPlayerIndexProvider>().Current;
        Assert.Equal(pairsBefore + 1, index.GetPair(Team(app, "T1"), Team(app, "T8"))!.PlayerIds.Count);
        Assert.NotNull(index.GetPlayersByName("fresh rookie").SingleOrDefault());
    }

    [Fact]
    [Trait("Category", "NFR-R4")]
    public async Task AFailingSource_IsLogged_AndChangesNothing()
    {
        await using var app = await StartAsync();
        source.Error = new HttpRequestException("BALLDONTLIE still answers 429 after 3 retries.");

        var result = await app.Services.GetRequiredService<IDataSyncService>().SynchronizeAsync(SyncTrigger.Scheduled);

        Assert.Equal(SyncStatus.Failed, result!.Status);
        Assert.Contains("429", result.Error, StringComparison.Ordinal);
        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<HoopTacToeDbContext>();
        Assert.Equal(SyncStatus.Failed, (await db.SyncLogs.SingleAsync()).Status);
        Assert.False(await db.Players.AnyAsync(p => p.BbrefId.StartsWith("bdl-")));
    }

    [Fact]
    public async Task AdminEndpoints_NeedTheAdminRole()
    {
        await using var app = await StartAsync();
        using var player = await app.SignedInClientAsync("player");
        using var admin = await app.SignedInClientAsync("boss");
        Assert.True(await NbaDataCommands.MakeAdminAsync(app.Services, "boss"));
        await admin.LoginAsync("boss", "password1"); // a new cookie carries the role at once

        Assert.Equal(HttpStatusCode.Forbidden, (await player.Http.PostAsync("/api/admin/sync", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await player.Http.GetAsync("/api/admin/sync-logs")).StatusCode);
        Assert.False((await player.Http.GetFromJsonAsync<JsonElement>("/api/me")).GetProperty("isAdmin").GetBoolean());

        Assert.True((await admin.Http.GetFromJsonAsync<JsonElement>("/api/me")).GetProperty("isAdmin").GetBoolean());
        Assert.Equal(HttpStatusCode.Accepted, (await admin.Http.PostAsync("/api/admin/sync", null)).StatusCode);

        JsonElement status;
        var until = DateTime.UtcNow.AddSeconds(30);
        do
        {
            await Task.Delay(200);
            status = await admin.Http.GetFromJsonAsync<JsonElement>("/api/admin/sync-logs");
        }
        while (status.GetProperty("running").GetBoolean() && DateTime.UtcNow < until);

        var log = status.GetProperty("logs").EnumerateArray().Single();
        Assert.Equal(("Manual", "Succeeded"), (log.GetProperty("trigger").GetString(), log.GetProperty("status").GetString()));
    }

    private async Task<ApiTestApp> StartAsync()
    {
        var app = await ApiTestApp.StartAsync(fixture,
            new Dictionary<string, string> { ["DataSync:DailyEnabled"] = "false", ["DataSync:Season"] = "2011" },
            services => services.AddScoped<INbaDataProvider>(_ => source));
        await GameDataSeeder.SeedAsync(app.Services);
        return app;
    }

    private static int Team(ApiTestApp app, string code) =>
        app.Services.GetRequiredService<IPlayerIndexProvider>().Current.Teams.Single(t => t.Code == code).Id;

    private sealed class FakeSource : INbaDataProvider
    {
        public SourceRoster Roster { get; set; } = new("bdl", false, []);

        public Exception? Error { get; set; }

        public Task<SourceRoster> GetPlayersAsync(CancellationToken cancellationToken = default) =>
            Error is null ? Task.FromResult(Roster) : Task.FromException<SourceRoster>(Error);
    }
}
