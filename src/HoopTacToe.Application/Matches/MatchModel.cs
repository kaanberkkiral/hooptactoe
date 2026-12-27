using HoopTacToe.Application.Game;
using HoopTacToe.Application.Players;
using HoopTacToe.Domain.Enums;

namespace HoopTacToe.Application.Matches;

/// <summary>One participant as stored at match creation.</summary>
public sealed record MatchPlayer(int UserId, string UserName, Mark Mark, int ParticipantId, int RatingBefore);

/// <summary>Everything a session needs: ids from the database, the board and the index snapshot it was built from.</summary>
public sealed record MatchSetup(
    int MatchId,
    DifficultyMode Mode,
    MatchPlayer X,
    MatchPlayer O,
    GeneratedGrid Grid,
    IReadOnlyList<int> CellIds,
    PlayerIndex Index);

/// <summary>An input to a match; all inputs of one match are processed one at a time in receive order.</summary>
public abstract record MatchInput;

public sealed record PickCellInput(int UserId, int QuestionSeq, int Row, int Col) : MatchInput;

/// <summary><paramref name="Answer"/> is the option key (Easy/Medium) or the typed name (Hard).</summary>
public sealed record SubmitAnswerInput(int UserId, int QuestionSeq, string? Answer) : MatchInput;

public sealed record LeaveInput(int UserId) : MatchInput;

/// <summary>The user's last connection closed.</summary>
public sealed record DisconnectedInput(int UserId) : MatchInput;

/// <summary>The user (re)joined the match: state sync, and the grace timer stops.</summary>
public sealed record RejoinInput(int UserId) : MatchInput;

/// <summary>The server is stopping: the match ends as Cancelled without rating changes.</summary>
public sealed record ServerShutdownInput : MatchInput;

public enum TimerKind
{
    Countdown,
    CoinFlip,
    PickDeadline,
    QuestionDeadline,
    ReconnectGrace,
}

/// <summary>A timer callback; <paramref name="Token"/> must still match, otherwise the timer is stale and ignored.</summary>
public sealed record TimerInput(TimerKind Kind, int Token, int? UserId = null) : MatchInput;

/// <summary>Final state of a cell for the database.</summary>
public sealed record CellOutcome(
    int Row,
    int Col,
    CellState State,
    int? PickedByParticipantId,
    int? ClaimedByParticipantId,
    byte? OpenOrder,
    DateTimeOffset? OpenedAt,
    DateTimeOffset? ResolvedAt);

public sealed record AttemptRecord(int CellId, int ParticipantId, int? SelectedPlayerId, string? SubmittedText, DateTimeOffset ReceivedAt, AttemptOutcome Outcome);

/// <summary>How a match ended. <paramref name="Winner"/> is null for draws and abandoned matches.</summary>
public sealed record MatchOutcome(
    MatchStatus Status,
    EndReason? EndReason,
    Mark? Winner,
    IReadOnlyList<CellRefDto>? WinningLine,
    int? FirstPickerParticipantId,
    IReadOnlyList<CellOutcome> Cells,
    IReadOnlyList<AttemptRecord> Attempts,
    DateTimeOffset EndedAt)
{
    /// <summary>Result of the player with <paramref name="mark"/>; null when the match was abandoned.</summary>
    public MatchResult? ResultFor(Mark mark) => Status != MatchStatus.Finished
        ? null
        : Winner is null ? MatchResult.Draw : Winner == mark ? MatchResult.Win : MatchResult.Loss;
}
