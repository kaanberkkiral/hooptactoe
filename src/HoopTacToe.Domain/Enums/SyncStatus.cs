namespace HoopTacToe.Domain.Enums;

/// <summary>Outcome of a data synchronization run.</summary>
public enum SyncStatus : byte
{
    Running = 1,
    Succeeded = 2,
    Failed = 3,
}
