using HoopTacToe.Domain.Common;
using HoopTacToe.Domain.Enums;

namespace HoopTacToe.Domain.Entities;

/// <summary>Every answer a participant submitted for a cell, in server receive order.</summary>
public class AnswerAttempt : BaseEntity
{
    public int CellId { get; set; }

    public Cell Cell { get; set; } = null!;

    public int ParticipantId { get; set; }

    public MatchParticipant Participant { get; set; } = null!;

    /// <summary>Chosen option's player (Easy/Medium) or the resolved player (Hard).</summary>
    public int? SelectedPlayerId { get; set; }

    public Player? SelectedPlayer { get; set; }

    /// <summary>Raw text typed in Hard mode.</summary>
    public string? SubmittedText { get; set; }

    public DateTimeOffset ReceivedAt { get; set; }

    public AttemptOutcome Outcome { get; set; }
}
