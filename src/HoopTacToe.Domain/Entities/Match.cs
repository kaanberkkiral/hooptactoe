using HoopTacToe.Domain.Common;
using HoopTacToe.Domain.Enums;

namespace HoopTacToe.Domain.Entities;

/// <summary>A played match. Live state is kept in memory; this row stores the board and the result.</summary>
public class Match : BaseEntity
{
    public DifficultyMode Mode { get; set; }

    public MatchStatus Status { get; set; }

    public EndReason? EndReason { get; set; }

    /// <summary>Participant who won the coin flip and picked the first cell.</summary>
    public int? FirstPickerParticipantId { get; set; }

    public MatchParticipant? FirstPickerParticipant { get; set; }

    public DateTimeOffset StartedAt { get; set; }

    public DateTimeOffset? EndedAt { get; set; }

    public ICollection<MatchParticipant> Participants { get; set; } = [];

    public ICollection<BoardTeam> BoardTeams { get; set; } = [];

    public ICollection<Cell> Cells { get; set; } = [];
}
