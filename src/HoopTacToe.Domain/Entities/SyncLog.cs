using HoopTacToe.Domain.Common;
using HoopTacToe.Domain.Enums;

namespace HoopTacToe.Domain.Entities;

/// <summary>One current-season data synchronization run.</summary>
public class SyncLog : BaseEntity
{
    public DateTimeOffset StartedAt { get; set; }

    public DateTimeOffset? FinishedAt { get; set; }

    public SyncTrigger Trigger { get; set; }

    public SyncStatus Status { get; set; }

    public int PlayersUpdated { get; set; }

    public int StintsAdded { get; set; }

    public string? Error { get; set; }
}
