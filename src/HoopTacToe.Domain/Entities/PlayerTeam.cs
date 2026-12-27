using HoopTacToe.Domain.Common;

namespace HoopTacToe.Domain.Entities;

/// <summary>A player's regular-season stint with a franchise. One row per player and franchise.</summary>
public class PlayerTeam : BaseEntity
{
    public int PlayerId { get; set; }

    public Player Player { get; set; } = null!;

    public int TeamId { get; set; }

    public Team Team { get; set; } = null!;

    /// <summary>First season with the franchise (season end year).</summary>
    public int FromSeason { get; set; }

    /// <summary>Last season with the franchise (season end year).</summary>
    public int ToSeason { get; set; }
}
