using HoopTacToe.Domain.Entities;

namespace HoopTacToe.Application.Abstractions.Persistence;

public interface IBanRepository
{
    /// <summary>Adds a ban. Saved by <see cref="IUnitOfWork"/>.</summary>
    Task AddAsync(Ban ban, CancellationToken cancellationToken = default);

    Task<bool> ExistsAsync(string emailHash, CancellationToken cancellationToken = default);

    /// <summary>The most recent bans, newest first.</summary>
    Task<IReadOnlyList<Ban>> GetLatestAsync(int count, CancellationToken cancellationToken = default);
}
