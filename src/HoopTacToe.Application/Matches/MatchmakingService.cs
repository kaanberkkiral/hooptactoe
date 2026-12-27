using HoopTacToe.Application.Abstractions;
using HoopTacToe.Application.Abstractions.Persistence;
using HoopTacToe.Application.Players;
using HoopTacToe.Domain.Enums;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace HoopTacToe.Application.Matches;

/// <summary>Matchmaking settings (section <c>Matchmaking</c> in appsettings.json).</summary>
public sealed class MatchmakingOptions
{
    public const string SectionName = "Matchmaking";

    /// <summary>Accepted rating difference when a player starts waiting.</summary>
    public int InitialRatingWindow { get; set; } = 50;

    /// <summary>Added to the window every <see cref="RatingWindowStepSeconds"/> (RAD UC-05 3a); there is no upper limit.</summary>
    public int RatingWindowStep { get; set; } = 50;

    public int RatingWindowStepSeconds { get; set; } = 15;

    /// <summary>How often waiting players are re-paired and get a QueueStatus.</summary>
    public int TickSeconds { get; set; } = 1;

    /// <summary>No new matches start while this many are running (NFR-P4 expects 50).</summary>
    public int MaxConcurrentMatches { get; set; } = 100;

    internal IEnumerable<string> Validate()
    {
        if (InitialRatingWindow < 0 || RatingWindowStep < 0 || RatingWindowStepSeconds < 1 || TickSeconds < 1 || MaxConcurrentMatches < 1)
        {
            yield return "Matchmaking values must be positive (windows may be 0).";
        }
    }
}

public enum JoinQueueResult
{
    Queued,
    AlreadyQueued,
    InMatch,
    NoPlayerData,
    ServerBusy,
}

public interface IMatchmakingService
{
    /// <summary>UC-05: enters the queue of <paramref name="mode"/> (leaving any other queue) and tries to pair at once.</summary>
    Task<JoinQueueResult> JoinAsync(int userId, DifficultyMode mode, CancellationToken cancellationToken = default);

    /// <summary>UC-06: leaves the queue; false if the user was not waiting (e.g. a match was created at the same moment).</summary>
    bool Cancel(int userId);

    /// <summary>True while a match is being created for a user who was just taken out of the queue.</summary>
    bool IsStarting(int userId);

    /// <summary>Re-pairs with the widened windows and sends QueueStatus to everyone still waiting; runs every tick.</summary>
    Task TickAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// One queue per mode, guarded by one lock: joining, cancelling and pairing are atomic, so nobody is matched twice or
/// after cancelling (SDD 3.6). Each waiting player accepts opponents within a window that widens with waiting time;
/// a pair is made when the difference fits the wider window of the two, closest rating first.
/// </summary>
internal sealed partial class MatchmakingService(
    IMatchRegistry registry,
    IPlayerIndexProvider indexProvider,
    IServiceScopeFactory scopes,
    IClock clock,
    IMatchNotifier notifier,
    IOptions<MatchmakingOptions> options,
    ILogger<MatchmakingService> logger) : IMatchmakingService
{
    private readonly Lock gate = new();
    private readonly Dictionary<DifficultyMode, List<Entry>> queues = Enum.GetValues<DifficultyMode>().ToDictionary(m => m, _ => new List<Entry>());

    /// <summary>Users taken out of a queue whose match is still being created.</summary>
    private readonly HashSet<int> starting = [];

    public async Task<JoinQueueResult> JoinAsync(int userId, DifficultyMode mode, CancellationToken cancellationToken = default)
    {
        if (!indexProvider.Current.IsLoaded)
        {
            return JoinQueueResult.NoPlayerData;
        }

        if (registry.IsInRunningMatch(userId))
        {
            return JoinQueueResult.InMatch;
        }

        if (registry.RunningCount >= options.Value.MaxConcurrentMatches)
        {
            return JoinQueueResult.ServerBusy;
        }

        int rating;
        await using (var scope = scopes.CreateAsyncScope())
        {
            rating = (await scope.ServiceProvider.GetRequiredService<IRatingRepository>().GetAsync(userId, mode, cancellationToken)
                ?? throw new InvalidOperationException($"User {userId} has no {mode} rating.")).Points;
        }

        lock (gate)
        {
            if (starting.Contains(userId))
            {
                return JoinQueueResult.InMatch;
            }

            if (queues[mode].Any(e => e.UserId == userId))
            {
                return JoinQueueResult.AlreadyQueued;
            }

            RemoveFromQueues(userId);
            queues[mode].Add(new Entry(userId, rating, clock.UtcNow));
        }

        await PairAsync(mode, cancellationToken);
        return JoinQueueResult.Queued;
    }

    public bool Cancel(int userId)
    {
        lock (gate)
        {
            return RemoveFromQueues(userId);
        }
    }

    public bool IsStarting(int userId)
    {
        lock (gate)
        {
            return starting.Contains(userId);
        }
    }

    public async Task TickAsync(CancellationToken cancellationToken = default)
    {
        foreach (var mode in queues.Keys)
        {
            await PairAsync(mode, cancellationToken);
        }

        List<(int UserId, int Seconds)> waiting;
        var now = clock.UtcNow;
        lock (gate)
        {
            waiting = queues.Values.SelectMany(q => q).Select(e => (e.UserId, (int)(now - e.JoinedAt).TotalSeconds)).ToList();
        }

        foreach (var (userId, seconds) in waiting)
        {
            try
            {
                await notifier.User(userId).QueueStatus(seconds);
            }
#pragma warning disable CA1031 // One unreachable client must not stop matchmaking.
            catch (Exception ex)
#pragma warning restore CA1031
            {
                LogStatusFailed(ex, userId);
            }
        }
    }

    /// <summary>The accepted rating difference of a waiting player.</summary>
    internal int Window(DateTimeOffset joinedAt, DateTimeOffset now)
    {
        var settings = options.Value;
        var steps = (int)((now - joinedAt).TotalSeconds / settings.RatingWindowStepSeconds);
        return settings.InitialRatingWindow + steps * settings.RatingWindowStep;
    }

    private async Task PairAsync(DifficultyMode mode, CancellationToken cancellationToken)
    {
        var pairs = new List<(Entry A, Entry B)>();
        var now = clock.UtcNow;
        lock (gate)
        {
            var queue = queues[mode];
            foreach (var a in queue.OrderBy(e => e.JoinedAt).ToList())
            {
                if (!queue.Contains(a))
                {
                    continue;
                }

                var b = queue
                    .Where(o => o != a && Math.Abs(o.Rating - a.Rating) <= Math.Max(Window(a.JoinedAt, now), Window(o.JoinedAt, now)))
                    .OrderBy(o => Math.Abs(o.Rating - a.Rating))
                    .ThenBy(o => o.JoinedAt)
                    .FirstOrDefault();
                if (b is null)
                {
                    continue;
                }

                queue.Remove(a);
                queue.Remove(b);
                starting.Add(a.UserId);
                starting.Add(b.UserId);
                pairs.Add((a, b));
            }
        }

        foreach (var (a, b) in pairs)
        {
            try
            {
                var matchId = await registry.StartAsync(a.UserId, b.UserId, mode, cancellationToken);
                LogPaired(a.UserId, b.UserId, mode, matchId);
            }
#pragma warning disable CA1031 // A failed match start puts both players back in the queue.
            catch (Exception ex)
#pragma warning restore CA1031
            {
                LogStartFailed(ex, a.UserId, b.UserId, mode);
                lock (gate)
                {
                    queues[mode].Add(a);
                    queues[mode].Add(b);
                }
            }
            finally
            {
                lock (gate)
                {
                    starting.Remove(a.UserId);
                    starting.Remove(b.UserId);
                }
            }
        }
    }

    private bool RemoveFromQueues(int userId) =>
        queues.Values.Aggregate(false, (removed, queue) => queue.RemoveAll(e => e.UserId == userId) > 0 || removed);

    private sealed record Entry(int UserId, int Rating, DateTimeOffset JoinedAt);

    [LoggerMessage(Level = LogLevel.Information, Message = "Paired users {UserA} and {UserB} in {Mode}: match {MatchId}")]
    private partial void LogPaired(int userA, int userB, DifficultyMode mode, int matchId);

    [LoggerMessage(Level = LogLevel.Error, Message = "Match for users {UserA} and {UserB} in {Mode} could not start; both re-queued")]
    private partial void LogStartFailed(Exception exception, int userA, int userB, DifficultyMode mode);

    [LoggerMessage(Level = LogLevel.Warning, Message = "QueueStatus to user {UserId} failed")]
    private partial void LogStatusFailed(Exception exception, int userId);
}
