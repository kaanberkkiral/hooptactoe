using HoopTacToe.Application.Abstractions.Persistence;
using HoopTacToe.Domain.Entities;
using HoopTacToe.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace HoopTacToe.Persistence.Repositories;

internal sealed class RatingRepository(HoopTacToeDbContext db) : IRatingRepository
{
    public Task<Rating?> GetAsync(int userId, DifficultyMode mode, CancellationToken cancellationToken = default) =>
        db.Ratings
            .AsNoTracking()
            .FirstOrDefaultAsync(r => r.UserId == userId && r.Mode == mode, cancellationToken);

    public async Task<IReadOnlyList<Rating>> GetForUserAsync(int userId, CancellationToken cancellationToken = default) =>
        await db.Ratings.AsNoTracking().Where(r => r.UserId == userId).OrderBy(r => r.Mode).ToListAsync(cancellationToken);

    public Task CreateForUserAsync(int userId, int points, CancellationToken cancellationToken = default)
    {
        db.Ratings.AddRange(Enum.GetValues<DifficultyMode>().Select(mode => new Rating { UserId = userId, Mode = mode, Points = points }));
        return Task.CompletedTask;
    }

    public Task DeleteForUserAsync(int userId, CancellationToken cancellationToken = default) =>
        db.Ratings.IgnoreQueryFilters().Where(r => r.UserId == userId).ExecuteDeleteAsync(cancellationToken);

    public async Task<IReadOnlyList<RankedRating>> GetLeaderboardAsync(DifficultyMode mode, int page, int pageSize, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(page, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(pageSize, 1);

        var rows = await Ranked(mode)
            .OrderByDescending(r => r.Points)
            .ThenByDescending(r => r.Wins)
            .ThenBy(r => r.UserName)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        var first = (page - 1) * pageSize + 1;
        return rows.Select((r, i) => r.ToRanked(first + i)).ToList();
    }

    public async Task<RankedRating?> GetPositionAsync(int userId, DifficultyMode mode, CancellationToken cancellationToken = default)
    {
        var ranked = Ranked(mode);
        var own = await ranked.FirstOrDefaultAsync(r => r.UserId == userId, cancellationToken);
        if (own is null)
        {
            return null;
        }

        // Rows ahead in the leaderboard order: more points, same points and more wins, or same both and an earlier name.
        var ahead = await ranked.CountAsync(
            r => r.Points > own.Points
                || (r.Points == own.Points && r.Wins > own.Wins)
                || (r.Points == own.Points && r.Wins == own.Wins && string.Compare(r.UserName, own.UserName) < 0),
            cancellationToken);

        return own.ToRanked(ahead + 1);
    }

    public async Task ApplyResultAsync(DifficultyMode mode, IReadOnlyCollection<RatingUpdate> updates, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(updates);

        foreach (var update in updates)
        {
            var rating = await db.Ratings.FirstOrDefaultAsync(r => r.UserId == update.UserId && r.Mode == mode, cancellationToken)
                ?? throw new InvalidOperationException(
                    $"User {update.UserId} has no {mode} rating; ratings are created at registration.");

            rating.Points = update.Points;
            rating.FloorReached = update.FloorReached;
            switch (update.Result)
            {
                case MatchResult.Win:
                    rating.Wins++;
                    break;
                case MatchResult.Draw:
                    rating.Draws++;
                    break;
                case MatchResult.Loss:
                    rating.Losses++;
                    break;
            }
        }
    }

    /// <summary>Ratings of active users with at least one finished match in the mode, joined with the user name.</summary>
    private IQueryable<RankedRow> Ranked(DifficultyMode mode) =>
        from r in db.Ratings.AsNoTracking()
        join u in db.Users on r.UserId equals u.Id
        where r.Mode == mode && u.IsActive && r.Wins + r.Draws + r.Losses > 0
        select new RankedRow { UserId = r.UserId, UserName = u.UserName!, Points = r.Points, Wins = r.Wins, Draws = r.Draws, Losses = r.Losses };

    // Object initializer (not a constructor) so EF can still filter and order on the projected members.
    private sealed class RankedRow
    {
        public int UserId { get; init; }

        public string UserName { get; init; } = null!;

        public int Points { get; init; }

        public int Wins { get; init; }

        public int Draws { get; init; }

        public int Losses { get; init; }

        public RankedRating ToRanked(int position) => new(position, UserId, UserName, Points, Wins, Draws, Losses);
    }
}
