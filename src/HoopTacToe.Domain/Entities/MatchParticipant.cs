using HoopTacToe.Domain.Common;
using HoopTacToe.Domain.Enums;

namespace HoopTacToe.Domain.Entities;

/// <summary>One of the two users of a match.</summary>
public class MatchParticipant : BaseEntity
{
    public int MatchId { get; set; }

    public Match Match { get; set; } = null!;

    /// <summary>Identity user id (the user entity lives in the persistence layer).</summary>
    public int UserId { get; set; }

    public Mark Mark { get; set; }

    public MatchResult? Result { get; set; }

    public int RatingBefore { get; set; }

    public int? RatingAfter { get; set; }

    public ICollection<AnswerAttempt> AnswerAttempts { get; set; } = [];
}
