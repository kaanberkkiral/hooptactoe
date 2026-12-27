namespace HoopTacToe.Domain.Enums;

/// <summary>Why a match ended.</summary>
public enum EndReason : byte
{
    Line = 1,
    Draw = 2,
    EarlyDraw = 3,
    Forfeit = 4,
    Cancelled = 5,
}
