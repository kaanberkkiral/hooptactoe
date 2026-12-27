using System.ComponentModel.DataAnnotations;
using HoopTacToe.Application.Abstractions.Persistence;
using HoopTacToe.Application.Security;
using HoopTacToe.Application.Sync;
using HoopTacToe.Domain.Entities;
using HoopTacToe.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HoopTacToe.Web.Controllers;

public sealed record SyncLogDto(int Id, SyncTrigger Trigger, SyncStatus Status, DateTimeOffset StartedAt, DateTimeOffset? FinishedAt, int PlayersUpdated, int StintsAdded, string? Error);

public sealed record SyncStatusDto(bool Running, IReadOnlyList<SyncLogDto> Logs);

/// <summary>UC-15 for administrators: start a current-season sync and read the sync logs.</summary>
[ApiController]
[Route("api/admin")]
[Authorize(Roles = Roles.Admin)]
public sealed class AdminController(IDataSyncService sync, ISyncLogRepository logs) : ControllerBase
{
    /// <summary>Starts a sync in the background (it can take minutes with the BALLDONTLIE free tier).</summary>
    [HttpPost("sync")]
    public IActionResult StartSync() =>
        sync.TryStartInBackground(SyncTrigger.Manual)
            ? Accepted("/api/admin/sync-logs")
            : Problem("A synchronization is already running.", statusCode: StatusCodes.Status409Conflict);

    [HttpGet("sync-logs")]
    public async Task<SyncStatusDto> GetLogs([FromQuery, Range(1, 100)] int count = 20, CancellationToken cancellationToken = default)
    {
        var latest = await logs.GetLatestAsync(count, cancellationToken);
        return new SyncStatusDto(sync.IsRunning, latest.Select(ToDto).ToList());
    }

    private static SyncLogDto ToDto(SyncLog l) =>
        new(l.Id, l.Trigger, l.Status, l.StartedAt, l.FinishedAt, l.PlayersUpdated, l.StintsAdded, l.Error);
}
