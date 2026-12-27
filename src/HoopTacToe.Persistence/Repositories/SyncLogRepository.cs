using HoopTacToe.Application.Abstractions.Persistence;
using HoopTacToe.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace HoopTacToe.Persistence.Repositories;

internal sealed class SyncLogRepository(HoopTacToeDbContext db) : ISyncLogRepository
{
    public Task AddAsync(SyncLog log, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(log);

        db.SyncLogs.Add(log);
        return Task.CompletedTask;
    }

    public Task UpdateAsync(SyncLog log, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(log);

        db.SyncLogs.Update(log);
        return Task.CompletedTask;
    }

    public async Task<IReadOnlyList<SyncLog>> GetLatestAsync(int count, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(count, 1);

        return await db.SyncLogs
            .AsNoTracking()
            .OrderByDescending(l => l.StartedAt)
            .Take(count)
            .ToListAsync(cancellationToken);
    }
}
