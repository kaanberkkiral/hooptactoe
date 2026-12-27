using HoopTacToe.Domain.Entities;
using HoopTacToe.Domain.Enums;

namespace HoopTacToe.Application.Abstractions.Persistence;

/// <summary>New rating of one user after a match (computed by IRatingService).</summary>
public sealed record RatingUpdate(int UserId, MatchResult Result, int Points, bool FloorReached);

/// <summary>A leaderboard row: rating with the user's name and its 1-based position.</summary>
public sealed record RankedRating(int Position, int UserId, string UserName, int Points, int Wins, int Draws, int Losses);

public interface IRatingRepository
{
    Task<Rating?> GetAsync(int userId, DifficultyMode mode, CancellationToken cancellationToken = default);

    /// <summary>All ratings of a user (one per mode).</summary>
    Task<IReadOnlyList<Rating>> GetForUserAsync(int userId, CancellationToken cancellationToken = default);

    /// <summary>Adds one rating per mode with <paramref name="points"/> for a new user. Saved by <see cref="IUnitOfWork"/>.</summary>
    Task CreateForUserAsync(int userId, int points, CancellationToken cancellationToken = default);

    /// <summary>Deletes all ratings of a user immediately (account deletion).</summary>
    Task DeleteForUserAsync(int userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Ratings of one mode with at least one finished match, best first: points, then wins, then user name.
    /// <paramref name="page"/> is 1-based.
    /// </summary>
    Task<IReadOnlyList<RankedRating>> GetLeaderboardAsync(DifficultyMode mode, int page, int pageSize, CancellationToken cancellationToken = default);

    /// <summary>The user's leaderboard row, or null if the user has not finished a match in this mode.</summary>
    Task<RankedRating?> GetPositionAsync(int userId, DifficultyMode mode, CancellationToken cancellationToken = default);

    /// <summary>
    /// Writes the new points, FloorReached and the result count of each user's rating in <paramref name="mode"/>.
    /// Idempotency comes from the guard in <see cref="IMatchRepository.SaveResultAsync"/>:
    /// call this only when that returned true, in the same transaction.
    /// </summary>
    Task ApplyResultAsync(DifficultyMode mode, IReadOnlyCollection<RatingUpdate> updates, CancellationToken cancellationToken = default);
}
