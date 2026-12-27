namespace HoopTacToe.Domain.Enums;

/// <summary>What started a data synchronization.</summary>
public enum SyncTrigger : byte
{
    Scheduled = 1,
    Manual = 2,
}
