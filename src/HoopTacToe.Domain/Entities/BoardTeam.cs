using HoopTacToe.Domain.Common;
using HoopTacToe.Domain.Enums;

namespace HoopTacToe.Domain.Entities;

/// <summary>One of the six franchises of a board: three per axis.</summary>
public class BoardTeam : BaseEntity
{
    public int MatchId { get; set; }

    public Match Match { get; set; } = null!;

    public int TeamId { get; set; }

    public Team Team { get; set; } = null!;

    public BoardAxis Axis { get; set; }

    /// <summary>Position on the axis, 0–2.</summary>
    public byte Position { get; set; }
}
