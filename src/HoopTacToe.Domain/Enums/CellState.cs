namespace HoopTacToe.Domain.Enums;

/// <summary>State of one board cell.</summary>
public enum CellState : byte
{
    Unopened = 1,
    Open = 2,
    Claimed = 3,
    Neutral = 4,
}
