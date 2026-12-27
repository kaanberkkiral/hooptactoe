using HoopTacToe.Domain.Entities;

namespace HoopTacToe.Application.Abstractions.Persistence;

public interface IMatchRepository
{
    /// <summary>Adds a new match with its participants, board teams and cells. Saved by <see cref="IUnitOfWork"/>.</summary>
    Task CreateAsync(Match match, CancellationToken cancellationToken = default);

    /// <summary>
    /// Stores the final state of a running match: status, end reason, first picker, participant results,
    /// the given cells (matched by row and column) and the answer attempts.
    /// The Running → final status change is executed immediately as a guarded update, so call this inside
    /// <see cref="IUnitOfWork.BeginTransactionAsync"/> together with <see cref="IRatingRepository.ApplyResultAsync"/>.
    /// </summary>
    /// <returns>False if the match is no longer running (already saved); nothing is changed then.</returns>
    Task<bool> SaveResultAsync(
        Match match,
        IReadOnlyCollection<Cell> cells,
        IReadOnlyCollection<AnswerAttempt> attempts,
        CancellationToken cancellationToken = default);

    /// <summary>Marks matches left running by a crash as cancelled (start-up recovery).</summary>
    /// <returns>Number of matches cancelled.</returns>
    Task<int> MarkRunningAsCancelledAsync(CancellationToken cancellationToken = default);

    /// <summary>A user's ended matches with participants, newest first. <paramref name="page"/> is 1-based.</summary>
    Task<IReadOnlyList<Match>> GetHistoryAsync(int userId, int page, int pageSize, CancellationToken cancellationToken = default);
}
