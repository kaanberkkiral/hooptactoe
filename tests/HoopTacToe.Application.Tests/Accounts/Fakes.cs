using HoopTacToe.Application.Abstractions.Identity;
using HoopTacToe.Application.Abstractions.Persistence;
using HoopTacToe.Domain.Entities;
using HoopTacToe.Domain.Enums;

namespace HoopTacToe.Application.Tests.Accounts;

/// <summary>In-memory account store: names unique case-insensitively, like Identity.</summary>
internal sealed class FakeAccountStore : IUserAccountStore
{
    public Dictionary<int, UserAccount> Users { get; } = [];

    public Task<AccountCreation> CreateAsync(string userName, string email, string password, CancellationToken cancellationToken = default)
    {
        if (Users.Values.Any(u => string.Equals(u.UserName, userName, StringComparison.OrdinalIgnoreCase)))
        {
            return Task.FromResult(new AccountCreation(null, [new AccountError(AccountField.UserName, "taken")]));
        }

        var id = Users.Count + 1;
        Users[id] = new UserAccount(id, userName, email, true);
        return Task.FromResult(new AccountCreation(id, []));
    }

    public UserAccount Add(string userName, bool active = true)
    {
        var id = Users.Count + 1;
        return Users[id] = new UserAccount(id, userName, $"{userName}@example.test", active);
    }

    public Task<UserAccount?> FindByIdAsync(int userId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Users.GetValueOrDefault(userId));

    public Task<UserAccount?> FindByUserNameAsync(string userName, CancellationToken cancellationToken = default) =>
        Task.FromResult(Users.Values.FirstOrDefault(u => string.Equals(u.UserName, userName, StringComparison.OrdinalIgnoreCase)));

    public Task<UserAccount?> FindByEmailAsync(string email, CancellationToken cancellationToken = default) =>
        Task.FromResult(Users.Values.FirstOrDefault(u => string.Equals(u.Email, email.Trim(), StringComparison.OrdinalIgnoreCase)));

    public Task<IReadOnlyList<UserListEntry>> SearchAsync(string query, int skip, int take, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<UserListEntry>>(Users.Values
            .Where(u => u.IsActive && u.UserName.Contains(query, StringComparison.OrdinalIgnoreCase))
            .OrderBy(u => u.UserName)
            .Skip(skip)
            .Take(take)
            .Select(u => new UserListEntry(u, Admins.Contains(u.Id)))
            .ToList());

    public Task DeactivateAsync(int userId, CancellationToken cancellationToken = default)
    {
        Users[userId] = Users[userId] with { IsActive = false };
        return Task.CompletedTask;
    }

    public Task<IReadOnlyDictionary<int, UserAccount>> GetByIdsAsync(IEnumerable<int> userIds, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyDictionary<int, UserAccount>>(userIds.Where(Users.ContainsKey).ToDictionary(id => id, id => Users[id]));

    public HashSet<int> Admins { get; } = [];

    public Task<bool> IsAdminAsync(int userId, CancellationToken cancellationToken = default) => Task.FromResult(Admins.Contains(userId));

    public Task<bool> MakeAdminAsync(string userName, CancellationToken cancellationToken = default) => Task.FromResult(false);

    public Task AnonymizeAsync(int userId, CancellationToken cancellationToken = default)
    {
        Users[userId] = new UserAccount(userId, $"deleted-{userId}", null, false);
        return Task.CompletedTask;
    }
}

internal sealed class FakeRatingRepository : IRatingRepository
{
    public List<Rating> Ratings { get; } = [];

    public List<RankedRating> Leaderboard { get; } = [];

    public Task<Rating?> GetAsync(int userId, DifficultyMode mode, CancellationToken cancellationToken = default) =>
        Task.FromResult(Ratings.FirstOrDefault(r => r.UserId == userId && r.Mode == mode));

    public Task<IReadOnlyList<Rating>> GetForUserAsync(int userId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<Rating>>(Ratings.Where(r => r.UserId == userId).ToList());

    public Task CreateForUserAsync(int userId, int points, CancellationToken cancellationToken = default)
    {
        Ratings.AddRange(Enum.GetValues<DifficultyMode>().Select(m => new Rating { UserId = userId, Mode = m, Points = points }));
        return Task.CompletedTask;
    }

    public Task DeleteForUserAsync(int userId, CancellationToken cancellationToken = default)
    {
        Ratings.RemoveAll(r => r.UserId == userId);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<RankedRating>> GetLeaderboardAsync(DifficultyMode mode, int page, int pageSize, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<RankedRating>>(Leaderboard.Skip((page - 1) * pageSize).Take(pageSize).ToList());

    public Task<RankedRating?> GetPositionAsync(int userId, DifficultyMode mode, CancellationToken cancellationToken = default) =>
        Task.FromResult(Leaderboard.FirstOrDefault(r => r.UserId == userId));

    public Task ApplyResultAsync(DifficultyMode mode, IReadOnlyCollection<RatingUpdate> updates, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;
}

/// <summary>Records whether the transaction was committed.</summary>
internal sealed class FakeUnitOfWork : IUnitOfWork
{
    public int Commits { get; private set; }

    public int Rollbacks { get; private set; }

    public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) => Task.FromResult(0);

    public Task<IUnitOfWorkTransaction> BeginTransactionAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IUnitOfWorkTransaction>(new Transaction(this));

    private sealed class Transaction(FakeUnitOfWork owner) : IUnitOfWorkTransaction
    {
        public Task CommitAsync(CancellationToken cancellationToken = default)
        {
            owner.Commits++;
            return Task.CompletedTask;
        }

        public Task RollbackAsync(CancellationToken cancellationToken = default)
        {
            owner.Rollbacks++;
            return Task.CompletedTask;
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
