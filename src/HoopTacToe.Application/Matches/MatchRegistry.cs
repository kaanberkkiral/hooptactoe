using System.Collections.Concurrent;
using HoopTacToe.Application.Abstractions;
using HoopTacToe.Application.Game;
using HoopTacToe.Domain.Enums;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace HoopTacToe.Application.Matches;

/// <summary>Answers "is this user playing right now?" (used by the Hard mode player search).</summary>
public interface IActiveMatchLookup
{
    bool IsInRunningMatch(int userId, DifficultyMode? mode = null);

    /// <summary>The user's running match, if any (a reloaded page uses it to rejoin).</summary>
    int? GetMatchId(int userId);
}

/// <summary>All running matches in memory (singleton); a user is in at most one match.</summary>
public interface IMatchRegistry : IActiveMatchLookup
{
    int RunningCount { get; }

    /// <summary>Creates, stores and starts a match for two users; both receive MatchFound.</summary>
    Task<int> StartAsync(int userA, int userB, DifficultyMode mode, CancellationToken cancellationToken = default);

    /// <summary>Posts an input to the match if <paramref name="userId"/> plays in <paramref name="matchId"/>; false otherwise.</summary>
    bool Post(int userId, int matchId, MatchInput input);

    /// <summary>The user's last connection closed: starts the reconnection grace period of their match, if any.</summary>
    void UserDisconnected(int userId);

    /// <summary>The user's account is being removed: forfeits their running match, if any, and waits until it is saved.</summary>
    Task ForfeitAsync(int userId, CancellationToken cancellationToken = default);

    /// <summary>The real photo address of an Easy cell, only for a participant of the running match.</summary>
    string? GetPhotoSource(int userId, int matchId, int row, int col);

    /// <summary>Server shutdown: cancels every running match (no rating change) and waits until each is saved.</summary>
    Task ShutdownAsync(CancellationToken cancellationToken = default);
}

internal sealed class MatchRegistry(
    MatchFactory factory,
    IAnswerValidator validator,
    IOptions<GameOptions> options,
    IClock clock,
    IMatchNotifier notifier,
    IMatchResultService results,
    ILoggerFactory loggerFactory,
    Random? random = null) : IMatchRegistry
{
    private readonly ConcurrentDictionary<int, MatchSession> sessions = new();
    private readonly ConcurrentDictionary<int, int> matchByUser = new();
    private readonly Random random = random ?? Random.Shared;

    public int RunningCount => sessions.Count;

    public bool IsInRunningMatch(int userId, DifficultyMode? mode = null) =>
        matchByUser.TryGetValue(userId, out var matchId)
        && sessions.TryGetValue(matchId, out var session)
        && (mode is null || session.Setup.Mode == mode);

    public int? GetMatchId(int userId) =>
        matchByUser.TryGetValue(userId, out var matchId) && sessions.ContainsKey(matchId) ? matchId : null;

    public async Task<int> StartAsync(int userA, int userB, DifficultyMode mode, CancellationToken cancellationToken = default)
    {
        var setup = await factory.CreateAsync(userA, userB, mode, random, cancellationToken: cancellationToken);
        var engine = new MatchEngine(setup, options.Value, validator, random);
        var session = new MatchSession(engine, clock, notifier, results, Remove, loggerFactory.CreateLogger<MatchSession>());

        sessions[setup.MatchId] = session;
        matchByUser[setup.X.UserId] = setup.MatchId;
        matchByUser[setup.O.UserId] = setup.MatchId;
        session.Start();
        return setup.MatchId;
    }

    public bool Post(int userId, int matchId, MatchInput input) =>
        matchByUser.TryGetValue(userId, out var current) && current == matchId
        && sessions.TryGetValue(matchId, out var session) && session.Post(input);

    public void UserDisconnected(int userId)
    {
        if (matchByUser.TryGetValue(userId, out var matchId) && sessions.TryGetValue(matchId, out var session))
        {
            session.Post(new DisconnectedInput(userId));
        }
    }

    public async Task ForfeitAsync(int userId, CancellationToken cancellationToken = default)
    {
        if (matchByUser.TryGetValue(userId, out var matchId) && sessions.TryGetValue(matchId, out var session))
        {
            session.Post(new LeaveInput(userId));
            await session.Completion.WaitAsync(cancellationToken);
        }
    }

    public string? GetPhotoSource(int userId, int matchId, int row, int col) =>
        row is >= 0 and < 3 && col is >= 0 and < 3
        && matchByUser.TryGetValue(userId, out var current) && current == matchId
        && sessions.TryGetValue(matchId, out var session)
            ? session.PhotoSource(row, col)
            : null;

    public async Task ShutdownAsync(CancellationToken cancellationToken = default)
    {
        var running = sessions.Values.ToList();
        foreach (var session in running)
        {
            session.Post(new ServerShutdownInput());
        }

        await Task.WhenAll(running.Select(s => s.Completion)).WaitAsync(cancellationToken);
    }

    private void Remove(MatchSession session)
    {
        sessions.TryRemove(session.Setup.MatchId, out _);
        matchByUser.TryRemove(new KeyValuePair<int, int>(session.Setup.X.UserId, session.Setup.MatchId));
        matchByUser.TryRemove(new KeyValuePair<int, int>(session.Setup.O.UserId, session.Setup.MatchId));
    }
}
