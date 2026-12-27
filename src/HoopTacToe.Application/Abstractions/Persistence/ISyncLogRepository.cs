using HoopTacToe.Domain.Entities;

namespace HoopTacToe.Application.Abstractions.Persistence;

public interface ISyncLogRepository
{
    /// <summary>Adds a log row. Saved by <see cref="IUnitOfWork"/>.</summary>
    Task AddAsync(SyncLog log, CancellationToken cancellationToken = default);

    /// <summary>Stores the new state of an existing log row (status, counts, error). Saved by <see cref="IUnitOfWork"/>.</summary>
    Task UpdateAsync(SyncLog log, CancellationToken cancellationToken = default);

    /// <summary>The most recent runs, newest first.</summary>
    Task<IReadOnlyList<SyncLog>> GetLatestAsync(int count, CancellationToken cancellationToken = default);
}
