using HoopTacToe.Application.Abstractions.Persistence;
using HoopTacToe.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace HoopTacToe.Persistence.Repositories;

internal sealed class BanRepository(HoopTacToeDbContext db) : IBanRepository
{
    public Task AddAsync(Ban ban, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(ban);

        db.Bans.Add(ban);
        return Task.CompletedTask;
    }

    public Task<bool> ExistsAsync(string emailHash, CancellationToken cancellationToken = default) =>
        db.Bans.AnyAsync(b => b.EmailHash == emailHash, cancellationToken);

    public async Task<IReadOnlyList<Ban>> GetLatestAsync(int count, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(count, 1);

        return await db.Bans
            .AsNoTracking()
            .OrderByDescending(b => b.CreatedAt)
            .ThenByDescending(b => b.Id)
            .Take(count)
            .ToListAsync(cancellationToken);
    }
}
