using HoopTacToe.Domain.Common;
using HoopTacToe.Domain.Enums;

namespace HoopTacToe.Domain.Entities;

/// <summary>One of the nine board cells. Its row and column franchises come from <see cref="BoardTeam"/>.</summary>
public class Cell : BaseEntity
{
    public int MatchId { get; set; }

    public Match Match { get; set; } = null!;

    /// <summary>Row index, 0–2.</summary>
    public byte Row { get; set; }

    /// <summary>Column index, 0–2.</summary>
    public byte Col { get; set; }

    public CellState State { get; set; }

    /// <summary>Correct player for Easy/Medium questions; null in Hard mode.</summary>
    public int? TargetPlayerId { get; set; }

    public Player? TargetPlayer { get; set; }

    public int? PickedByParticipantId { get; set; }

    public MatchParticipant? PickedByParticipant { get; set; }

    public int? ClaimedByParticipantId { get; set; }

    public MatchParticipant? ClaimedByParticipant { get; set; }

    /// <summary>1-based order in which the cell was opened during the match.</summary>
    public byte? OpenOrder { get; set; }

    public DateTimeOffset? OpenedAt { get; set; }

    public DateTimeOffset? ResolvedAt { get; set; }

    public ICollection<QuestionOption> Options { get; set; } = [];

    public ICollection<AnswerAttempt> AnswerAttempts { get; set; } = [];
}
