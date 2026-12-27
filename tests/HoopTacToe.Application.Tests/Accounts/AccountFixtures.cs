using HoopTacToe.Application.Abstractions;
using HoopTacToe.Application.Abstractions.Email;
using HoopTacToe.Application.Abstractions.Identity;
using HoopTacToe.Application.Abstractions.Persistence;
using HoopTacToe.Application.Accounts;
using HoopTacToe.Application.Matches;
using HoopTacToe.Domain.Entities;
using HoopTacToe.Domain.Enums;
using Microsoft.Extensions.Options;

namespace HoopTacToe.Application.Tests.Accounts;

/// <summary>Builds the internal account helpers on top of the fakes.</summary>
internal static class AccountFixtures
{
    public static IOptions<AccountOptions> Options(string key = "test-key-0123456789-0123456789-01") =>
        Microsoft.Extensions.Options.Options.Create(new AccountOptions { BannedEmailKey = key, AdminUserPageSize = 2 });

    public static BannedEmails BannedEmails(IBanRepository bans) => new(bans, Options());

    public static AccountRemover Remover(
        IUserAccountStore store, IRatingRepository ratings, IUnitOfWork unitOfWork, FakeMatches matches) =>
        new(store, ratings, unitOfWork, matches, matches, matches);
}

internal sealed class FakeBanRepository : IBanRepository
{
    public List<Ban> Bans { get; } = [];

    public Task AddAsync(Ban ban, CancellationToken cancellationToken = default)
    {
        Bans.Add(ban);
        return Task.CompletedTask;
    }

    public Task<bool> ExistsAsync(string emailHash, CancellationToken cancellationToken = default) =>
        Task.FromResult(Bans.Any(b => b.EmailHash == emailHash));

    public Task<IReadOnlyList<Ban>> GetLatestAsync(int count, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<Ban>>(Bans.AsEnumerable().Reverse().Take(count).ToList());
}

/// <summary>Matchmaking, registry and clock in one, recording what an account removal does with them.</summary>
internal sealed class FakeMatches : IMatchmakingService, IMatchRegistry, IClock
{
    public List<string> Calls { get; } = [];

    /// <summary>How often <see cref="IsStarting"/> still answers yes.</summary>
    public int StartingPolls { get; set; }

    /// <summary>Runs when a match is forfeited, to look at the state at that moment.</summary>
    public Action? OnForfeit { get; set; }

    public DateTimeOffset UtcNow => DateTimeOffset.UnixEpoch;

    public int RunningCount => 0;

    public Task Delay(TimeSpan duration, CancellationToken cancellationToken = default)
    {
        Calls.Add("wait");
        return Task.CompletedTask;
    }

    public bool Cancel(int userId)
    {
        Calls.Add("cancel queue");
        return true;
    }

    public bool IsStarting(int userId) => StartingPolls-- > 0;

    public Task ForfeitAsync(int userId, CancellationToken cancellationToken = default)
    {
        Calls.Add("forfeit");
        OnForfeit?.Invoke();
        return Task.CompletedTask;
    }

    public bool IsInRunningMatch(int userId, DifficultyMode? mode = null) => false;

    public int? GetMatchId(int userId) => null;

    public Task<JoinQueueResult> JoinAsync(int userId, DifficultyMode mode, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task TickAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task<int> StartAsync(int userA, int userB, DifficultyMode mode, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public bool Post(int userId, int matchId, MatchInput input) => throw new NotSupportedException();

    public void UserDisconnected(int userId) => throw new NotSupportedException();

    public string? GetPhotoSource(int userId, int matchId, int row, int col) => null;

    public Task ShutdownAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
}

internal sealed class FakeConnections : IUserConnections
{
    public List<int> Disconnected { get; } = [];

    public void Disconnect(int userId) => Disconnected.Add(userId);
}

internal sealed class FakeEmailSender : IEmailSender
{
    public List<EmailMessage> Sent { get; } = [];

    public void Enqueue(EmailMessage message) => Sent.Add(message);
}

/// <summary>Tokens are "{step}-{user}"; a user in <see cref="Used"/> has no valid token.</summary>
internal sealed class FakePasswordResetStore : IPasswordResetStore
{
    public HashSet<int> Used { get; } = [];

    public Dictionary<int, string> Passwords { get; } = [];

    public static string Token(int userId, PasswordResetStep step) => $"{step}-{userId}";

    public Task<string> CreateTokenAsync(int userId, PasswordResetStep step, CancellationToken cancellationToken = default) =>
        Task.FromResult(Token(userId, step));

    public Task<bool> IsValidAsync(int userId, PasswordResetStep step, string token, CancellationToken cancellationToken = default) =>
        Task.FromResult(!Used.Contains(userId) && token == Token(userId, step));

    public async Task<PasswordResetStatus> ResetAsync(int userId, string token, string newPassword, CancellationToken cancellationToken = default)
    {
        if (!await IsValidAsync(userId, PasswordResetStep.Form, token, cancellationToken))
        {
            return PasswordResetStatus.InvalidToken;
        }

        Used.Add(userId);
        Passwords[userId] = newPassword;
        return PasswordResetStatus.Changed;
    }
}
