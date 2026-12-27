using HoopTacToe.Domain.Common;
using HoopTacToe.Domain.Enums;

namespace HoopTacToe.Domain.Entities;

/// <summary>A user's rating in one difficulty mode. One row per user and mode.</summary>
public class Rating : BaseEntity
{
    /// <summary>Identity user id (the user entity lives in the persistence layer).</summary>
    public int UserId { get; set; }

    public DifficultyMode Mode { get; set; }

    public int Points { get; set; }

    public int Wins { get; set; }

    public int Draws { get; set; }

    public int Losses { get; set; }

    /// <summary>True once the rating reached 1000; from then on it never drops below 1000.</summary>
    public bool FloorReached { get; set; }
}
