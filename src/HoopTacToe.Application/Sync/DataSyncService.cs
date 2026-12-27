using HoopTacToe.Application.Abstractions;
using HoopTacToe.Application.Abstractions.Data;
using HoopTacToe.Application.Abstractions.Persistence;
using HoopTacToe.Application.Players;
using HoopTacToe.Domain.Entities;
using HoopTacToe.Domain.Enums;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace HoopTacToe.Application.Sync;

/// <summary>Current-season sync settings (section <c>DataSync</c> in appsettings.json).</summary>
public sealed class DataSyncOptions
{
    public const string SectionName = "DataSync";

    /// <summary><c>BallDontLie</c> (API, needs <c>BallDontLie:ApiKey</c>) or <c>Csv</c> (file made by tools/build_current_season.py).</summary>
    public string Source { get; set; } = "BallDontLie";

    public bool DailyEnabled { get; set; } = true;

    /// <summary>Time of the daily run, UTC, "HH:mm".</summary>
    public string DailyAtUtc { get; set; } = "06:00";

    /// <summary>Season end year to write (e.g. 2027 for 2026-27); empty = derived from the date (a season starts in August).</summary>
    public int? Season { get; set; }

    /// <summary>Source names this close (fuzzy score) to a stored name are skipped instead of added as new players.</summary>
    public int CloseNameScore { get; set; } = 90;

    internal IEnumerable<string> Validate()
    {
        if (Source is not ("BallDontLie" or "Csv"))
        {
            yield return "DataSync:Source must be BallDontLie or Csv.";
        }

        if (!TimeOnly.TryParseExact(DailyAtUtc, "HH:mm", out _))
        {
            yield return "DataSync:DailyAtUtc must be HH:mm.";
        }

        if (CloseNameScore is < 1 or > 100)
        {
            yield return "DataSync:CloseNameScore must be 1–100.";
        }
    }
}

public sealed record SyncResult(int LogId, SyncStatus Status, int PlayersUpdated, int StintsAdded, string? Error);

public interface IDataSyncService
{
    bool IsRunning { get; }

    /// <summary>
    /// UC-15: pulls the current rosters, writes new players and stints in one transaction, logs the run and reloads
    /// the player index. Returns null if a sync is already running. A failure keeps the old data and is logged.
    /// </summary>
    Task<SyncResult?> SynchronizeAsync(SyncTrigger trigger, CancellationToken cancellationToken = default);

    /// <summary>Starts a manual sync in the background (admin); false if one is already running.</summary>
    bool TryStartInBackground(SyncTrigger trigger);
}

internal sealed partial class DataSyncService(
    IServiceScopeFactory scopes,
    IPlayerIndexProvider indexProvider,
    INameMatcher nameMatcher,
    IClock clock,
    IOptions<DataSyncOptions> options,
    ILogger<DataSyncService> logger) : IDataSyncService
{
    private readonly SemaphoreSlim gate = new(1, 1);

    public bool IsRunning => gate.CurrentCount == 0;

    /// <summary>Season end year (Basketball-Reference convention): from August on, the next year's season.</summary>
    public static int SeasonFor(DateTimeOffset date) => date.Month >= 8 ? date.Year + 1 : date.Year;

    public bool TryStartInBackground(SyncTrigger trigger)
    {
        if (IsRunning)
        {
            return false;
        }

        _ = Task.Run(() => SynchronizeAsync(trigger));
        return true;
    }

    public async Task<SyncResult?> SynchronizeAsync(SyncTrigger trigger, CancellationToken cancellationToken = default)
    {
        if (!await gate.WaitAsync(0, cancellationToken))
        {
            return null;
        }

        try
        {
            var log = new SyncLog { StartedAt = clock.UtcNow, Trigger = trigger, Status = SyncStatus.Running };
            await SaveLogAsync(log, add: true, cancellationToken);

            try
            {
                var (playersUpdated, stintsAdded) = await RunAsync(cancellationToken);
                (log.Status, log.PlayersUpdated, log.StintsAdded) = (SyncStatus.Succeeded, playersUpdated, stintsAdded);
            }
#pragma warning disable CA1031 // Any failure is logged; the existing data stays in use (RAD UC-15 1a).
            catch (Exception ex)
#pragma warning restore CA1031
            {
                LogFailed(ex);
                (log.Status, log.Error) = (SyncStatus.Failed, Truncate(ex.Message));
            }

            log.FinishedAt = clock.UtcNow;
            await SaveLogAsync(log, add: false, CancellationToken.None);
            return new SyncResult(log.Id, log.Status, log.PlayersUpdated, log.StintsAdded, log.Error);
        }
        finally
        {
            gate.Release();
        }
    }

    private async Task<(int PlayersUpdated, int StintsAdded)> RunAsync(CancellationToken cancellationToken)
    {
        var settings = options.Value;
        var season = settings.Season ?? SeasonFor(clock.UtcNow);

        await using var scope = scopes.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var roster = await services.GetRequiredService<INbaDataProvider>().GetPlayersAsync(cancellationToken);

        var playerRepository = services.GetRequiredService<IPlayerRepository>();
        var teams = await services.GetRequiredService<ITeamRepository>().GetFranchisesAsync(cancellationToken);
        var known = (await playerRepository.GetAllWithFranchisesAsync(cancellationToken))
            .Select(p => new KnownPlayer(p.Id, p.BbrefId, p.NormalizedName, p.NbaPersonId, p.FromYear, p.ToYear,
                p.PlayerTeams.Select(pt => pt.TeamId).ToHashSet()))
            .ToList();

        var changes = RosterMatcher.Match(roster, known, teams, season, nameMatcher, settings.CloseNameScore);
        LogMatched(roster.Source, roster.Players.Count, changes.Matched, changes.Stints.Count, changes.NewPlayers.Count, changes.Skipped.Count);
        foreach (var skipped in changes.Skipped.Take(50))
        {
            LogSkipped(skipped);
        }

        var unitOfWork = services.GetRequiredService<IUnitOfWork>();
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);

        await playerRepository.UpsertManyAsync(changes.NewPlayers.Select(n => new Player
        {
            BbrefId = n.BbrefId,
            NbaPersonId = n.NbaPersonId,
            FullName = n.FullName,
            NormalizedName = n.NormalizedName,
            FromYear = season,
            ToYear = season,
        }), cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        var ids = await playerRepository.GetIdsByBbrefIdAsync(cancellationToken);
        var stints = changes.Stints
            .Concat(changes.NewPlayers.Select(n => new StintChange(ids[n.BbrefId], n.TeamId)))
            .Select(s => new PlayerTeam { PlayerId = s.PlayerId, TeamId = s.TeamId, FromSeason = season, ToSeason = season })
            .ToList();
        var stintsAdded = await services.GetRequiredService<IPlayerTeamRepository>().UpsertManyAsync(stints, cancellationToken);
        await playerRepository.ExtendCareersAsync(stints.Select(s => s.PlayerId).Distinct().ToList(), season, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        // Running matches keep the snapshot they started with; new matches use the new data.
        await indexProvider.ReloadAsync(cancellationToken);
        return (stints.Select(s => s.PlayerId).Distinct().Count(), stintsAdded);
    }

    private async Task SaveLogAsync(SyncLog log, bool add, CancellationToken cancellationToken)
    {
        // Its own scope: a failed sync's half-done changes must not be saved together with the log.
        await using var scope = scopes.CreateAsyncScope();
        var logs = scope.ServiceProvider.GetRequiredService<ISyncLogRepository>();
        if (add)
        {
            await logs.AddAsync(log, cancellationToken);
        }
        else
        {
            await logs.UpdateAsync(log, cancellationToken);
        }

        await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync(cancellationToken);
    }

    private static string Truncate(string text) => text.Length > 1000 ? text[..1000] : text;

    [LoggerMessage(Level = LogLevel.Information,
        Message = "Sync from {Source}: {Count} source players, {Matched} matched, {Stints} stints to write, {New} new players, {Skipped} skipped")]
    private partial void LogMatched(string source, int count, int matched, int stints, int @new, int skipped);

    [LoggerMessage(Level = LogLevel.Information, Message = "Sync skipped {Reason}")]
    private partial void LogSkipped(string reason);

    [LoggerMessage(Level = LogLevel.Error, Message = "Data sync failed; the existing data stays in use")]
    private partial void LogFailed(Exception exception);
}
