using System.Globalization;
using System.Threading.RateLimiting;
using HoopTacToe.Application.Abstractions.Identity;
using HoopTacToe.Application.Matches;
using HoopTacToe.Web.Security;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Options;

namespace HoopTacToe.Web.Hubs;

/// <summary>Pushes match messages to every connection of a user (SignalR user = NameIdentifier claim).</summary>
internal sealed class SignalRMatchNotifier(IHubContext<MatchHub, IMatchClient> hub) : IMatchNotifier
{
    public IMatchClient User(int userId) => hub.Clients.User(userId.ToString(CultureInfo.InvariantCulture));
}

/// <summary>
/// Open hub connections per user: a user counts as disconnected only when the last tab closes, and removing an account
/// closes all of them (an open connection does not check the cookie again).
/// </summary>
public sealed class ConnectionTracker : IUserConnections
{
    private readonly Lock gate = new();
    private readonly Dictionary<int, HashSet<HubCallerContext>> connections = [];

    public void Connected(int userId, HubCallerContext connection)
    {
        lock (gate)
        {
            if (!connections.TryGetValue(userId, out var open))
            {
                connections[userId] = open = [];
            }

            open.Add(connection);
        }
    }

    /// <summary>True when this was the user's last connection.</summary>
    public bool Disconnected(int userId, HubCallerContext connection)
    {
        lock (gate)
        {
            if (!connections.TryGetValue(userId, out var open) || !open.Remove(connection) || open.Count > 0)
            {
                return false;
            }

            return connections.Remove(userId);
        }
    }

    public void Disconnect(int userId)
    {
        HubCallerContext[] open;
        lock (gate)
        {
            open = connections.TryGetValue(userId, out var found) ? [.. found] : [];
        }

        foreach (var connection in open)
        {
            connection.Abort();
        }
    }
}

/// <summary>Limits hub calls per connection (PROJECT.md §8) to stop scripted spamming.</summary>
internal sealed class HubRateLimitFilter(IOptions<RateLimitingOptions> options) : IHubFilter
{
    private const string LimiterKey = "rate-limiter";

    public async ValueTask<object?> InvokeMethodAsync(HubInvocationContext invocationContext, Func<HubInvocationContext, ValueTask<object?>> next)
    {
        var items = invocationContext.Context.Items;
        if (items[LimiterKey] is not RateLimiter limiter)
        {
            var settings = options.Value;
            limiter = new FixedWindowRateLimiter(new FixedWindowRateLimiterOptions
            {
                PermitLimit = settings.HubPermitLimit,
                Window = TimeSpan.FromSeconds(settings.HubWindowSeconds),
                QueueLimit = 0,
            });
            items[LimiterKey] = limiter;
        }

        using var lease = limiter.AttemptAcquire();
        if (!lease.IsAcquired)
        {
            throw new HubException("Too many requests.");
        }

        return await next(invocationContext);
    }

    public Task OnDisconnectedAsync(HubLifetimeContext context, Exception? exception, Func<HubLifetimeContext, Exception?, Task> next)
    {
        (context.Context.Items[LimiterKey] as IDisposable)?.Dispose();
        return next(context, exception);
    }
}
