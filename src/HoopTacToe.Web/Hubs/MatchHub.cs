using HoopTacToe.Application.Accounts;
using HoopTacToe.Application.Matches;
using HoopTacToe.Domain.Enums;
using HoopTacToe.Web.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace HoopTacToe.Web.Hubs;

/// <summary>
/// Matchmaking and gameplay (PROJECT.md §7, <c>/hubs/match</c>). The user always comes from the connection, never
/// from a parameter; the registry only forwards inputs for the caller's own match, and the match engine checks that
/// the action fits the current state (picker, question number, locks, penalty). Calls return whether the input was
/// accepted for processing, not whether the move was valid.
/// </summary>
[Authorize]
public sealed class MatchHub(
    IMatchmakingService matchmaking, IMatchRegistry registry, ConnectionTracker connections, IAccountService accounts) : Hub<IMatchClient>
{
    private const int MaxAnswerLength = 128;

    private int UserId => Context.User!.GetUserId();

    public Task<JoinQueueResult> JoinQueue(DifficultyMode mode)
    {
        if (!Enum.IsDefined(mode))
        {
            throw new HubException("Unknown mode.");
        }

        return matchmaking.JoinAsync(UserId, mode, Context.ConnectionAborted);
    }

    public bool CancelQueue() => matchmaking.Cancel(UserId);

    public bool PickCell(int matchId, int questionSeq, int row, int col) =>
        registry.Post(UserId, matchId, new PickCellInput(UserId, questionSeq, row, col));

    public bool SubmitAnswer(int matchId, int questionSeq, string? answer)
    {
        if (answer is { Length: > MaxAnswerLength })
        {
            throw new HubException("Answer is too long.");
        }

        return registry.Post(UserId, matchId, new SubmitAnswerInput(UserId, questionSeq, answer));
    }

    /// <summary>Leaving counts as a loss (forfeit).</summary>
    public bool LeaveMatch(int matchId) => registry.Post(UserId, matchId, new LeaveInput(UserId));

    /// <summary>After a page reload or reconnect: the match answers with StateSync.</summary>
    public bool Rejoin(int matchId) => registry.Post(UserId, matchId, new RejoinInput(UserId));

    /// <summary>
    /// Tracked before the check, so a ban at the same moment either is seen here or finds this connection to close.
    /// </summary>
    public override async Task OnConnectedAsync()
    {
        connections.Connected(UserId, Context);
        if (!await accounts.IsActiveAsync(UserId))
        {
            Context.Abort();
            return;
        }

        await base.OnConnectedAsync();
    }

    /// <summary>Only the user's last connection counts: a second tab staying open keeps the user in the game.</summary>
    public override Task OnDisconnectedAsync(Exception? exception)
    {
        if (connections.Disconnected(UserId, Context))
        {
            matchmaking.Cancel(UserId);
            registry.UserDisconnected(UserId);
        }

        return base.OnDisconnectedAsync(exception);
    }
}
