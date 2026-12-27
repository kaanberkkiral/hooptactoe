namespace HoopTacToe.Domain.Enums;

/// <summary>Persisted match status. Live phases (countdown, picking, ...) exist only in memory.</summary>
public enum MatchStatus : byte
{
    Running = 1,
    Finished = 2,
    Abandoned = 3,
    Cancelled = 4,
}
