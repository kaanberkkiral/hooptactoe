using HoopTacToe.Domain.Enums;

namespace HoopTacToe.Application.Matches;

/// <summary>
/// Server → client messages of the MatchHub (PROJECT.md §7). The Web layer implements it with a strongly typed
/// SignalR hub; the engine never sends the correct answer before a question is resolved.
/// </summary>
public interface IMatchClient
{
    Task QueueStatus(int waitSeconds);

    Task MatchFound(MatchStateDto state);

    Task CoinFlip(int firstPickerUserId);

    /// <summary><paramref name="questionSeq"/> is the number of the question the pick will open; PickCell must echo it.</summary>
    Task PickRequested(int pickerUserId, int questionSeq, DateTimeOffset deadline);

    Task QuestionOpened(QuestionDto question);

    /// <summary>Reasons: <c>wrong</c>, <c>ambiguous</c>, <c>locked</c>, <c>penalty</c>, <c>late</c>.</summary>
    Task AnswerRejected(string reason);

    Task PenaltyStarted(DateTimeOffset until);

    Task PlayersUnlocked();

    Task CellClaimed(CellResultDto result);

    Task CellNeutral(CellResultDto result);

    Task OpponentDisconnected(int graceSeconds);

    Task OpponentReconnected();

    Task StateSync(MatchStateDto state);

    Task MatchFinished(MatchFinishedDto result);
}

/// <summary>Sends <see cref="IMatchClient"/> messages to all connections of a user.</summary>
public interface IMatchNotifier
{
    IMatchClient User(int userId);
}

public static class AnswerRejections
{
    public const string Wrong = "wrong";
    public const string Ambiguous = "ambiguous";
    public const string Locked = "locked";
    public const string Penalty = "penalty";
    public const string Late = "late";
}

public enum MatchPhase
{
    Countdown,
    CoinFlip,
    Picking,
    QuestionOpen,

    /// <summary>A player is disconnected; no new question opens until they return or the grace period ends.</summary>
    WaitingForReconnect,
    Finished,
}

public sealed record TeamDto(int Id, string Code, string Name);

public sealed record MatchPlayerDto(int UserId, string UserName, Mark Mark, int Rating, bool Connected);

public sealed record CellRefDto(int Row, int Col);

/// <summary>
/// A board cell. Easy: <paramref name="Photo"/> is the target's photo on the grid from the start (the name is never
/// sent before the cell is resolved). <paramref name="Answer"/> is filled once the cell is resolved.
/// </summary>
public sealed record BoardCellDto(int Row, int Col, CellState State, Mark? ClaimedBy, PhotoDto? Photo, string? Answer);

public sealed record OptionDto(char Key, string Name);

/// <summary>
/// Easy mode grid photo. <paramref name="Url"/> is the server's photo proxy (<c>/api/match-photos/…</c>): the real
/// address can contain the player's name (Commons file names) or id, so it never reaches the client. Author and
/// license are set for Wikimedia Commons photos and must be shown; <paramref name="SourceUrl"/> (the Commons file
/// page, which names the player) is sent only once the cell is resolved.
/// </summary>
public sealed record PhotoDto(string Url, string? Author, string? License, string? LicenseUrl, string? SourceUrl);

/// <summary>An open question as both players see it: names only, without the correct one marked (Easy shows the photo on the grid).</summary>
public sealed record QuestionDto(int QuestionSeq, int Row, int Col, IReadOnlyList<OptionDto> Options, DateTimeOffset Deadline);

/// <summary>A resolved cell. <paramref name="Answer"/> names the accepted player, or for a neutral Easy/Medium cell the target.</summary>
public sealed record CellResultDto(int Row, int Col, Mark? Mark, string? ClaimedByUserName, string? Answer, PhotoDto? Photo = null);

/// <summary>The configured timer lengths of a match (GameOptions), so the client draws full timer bars.</summary>
public sealed record MatchTimingsDto(int CountdownSeconds, int CoinFlipSeconds, int PickSeconds, int AnswerSeconds, int PenaltySeconds, int ReconnectGraceSeconds);

/// <summary>Everything a client needs to draw the match (MatchFound, StateSync); <paramref name="You"/> is the receiver's mark.</summary>
public sealed record MatchStateDto(
    int MatchId,
    DifficultyMode Mode,
    MatchPhase Phase,
    Mark You,
    IReadOnlyList<MatchPlayerDto> Players,
    IReadOnlyList<TeamDto> Rows,
    IReadOnlyList<TeamDto> Columns,
    IReadOnlyList<BoardCellDto> Cells,
    int? PickerUserId,
    int NextQuestionSeq,
    DateTimeOffset? PhaseDeadline,
    QuestionDto? Question,
    bool YouAreLocked,
    DateTimeOffset? YourPenaltyUntil,
    MatchTimingsDto Timings);

/// <summary>End of match for one player. <paramref name="Result"/> is null for an abandoned match (no rating change).</summary>
public sealed record MatchFinishedDto(
    MatchResult? Result,
    MatchStatus Status,
    EndReason? EndReason,
    IReadOnlyList<CellRefDto>? WinningLine,
    int OldRating,
    int NewRating,
    string Rank,
    int Stars);
