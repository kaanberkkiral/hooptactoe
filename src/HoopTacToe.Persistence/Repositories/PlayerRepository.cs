using HoopTacToe.Application.Abstractions.Persistence;
using HoopTacToe.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace HoopTacToe.Persistence.Repositories;

internal sealed class PlayerRepository(HoopTacToeDbContext db) : IPlayerRepository
{
    // Keeps IN (...) lists well below SQL Server's 2,100 parameter limit.
    private const int LookupBatchSize = 1000;

    public async Task<IReadOnlyList<Player>> GetAllWithFranchisesAsync(CancellationToken cancellationToken = default) =>
        await db.Players
            .AsNoTracking()
            .Include(p => p.PlayerTeams)
            .AsSplitQuery()
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Player>> GetWellKnownWithPhotoAsync(CancellationToken cancellationToken = default) =>
        await db.Players
            .AsNoTracking()
            .Where(p => p.IsWellKnown && p.PhotoUrl != null)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyDictionary<string, int>> GetIdsByBbrefIdAsync(CancellationToken cancellationToken = default) =>
        await db.Players
            .AsNoTracking()
            .ToDictionaryAsync(p => p.BbrefId, p => p.Id, StringComparer.Ordinal, cancellationToken);

    public async Task<int> ExtendCareersAsync(IReadOnlyCollection<int> playerIds, int season, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(playerIds);

        var changed = 0;
        foreach (var batch in playerIds.Chunk(LookupBatchSize))
        {
            changed += await db.Players
                .Where(p => batch.Contains(p.Id) && p.ToYear < season)
                .ExecuteUpdateAsync(s => s.SetProperty(p => p.ToYear, season), cancellationToken);
        }

        return changed;
    }

    public async Task<int> UpsertManyAsync(IEnumerable<Player> players, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(players);

        var incoming = players
            .GroupBy(p => p.BbrefId, StringComparer.Ordinal)
            .Select(g => g.Last())
            .ToList();

        var existing = new Dictionary<string, Player>(StringComparer.Ordinal);
        foreach (var batch in incoming.Select(p => p.BbrefId).Chunk(LookupBatchSize))
        {
            var found = await db.Players
                .IgnoreQueryFilters()
                .Where(p => batch.Contains(p.BbrefId))
                .ToListAsync(cancellationToken);

            foreach (var player in found)
            {
                existing[player.BbrefId] = player;
            }
        }

        var changed = 0;
        foreach (var player in incoming)
        {
            if (!existing.TryGetValue(player.BbrefId, out var current))
            {
                db.Players.Add(player);
                changed++;
                continue;
            }

            current.NbaPersonId = player.NbaPersonId;
            current.FullName = player.FullName;
            current.NormalizedName = player.NormalizedName;
            current.PhotoUrl = player.PhotoUrl;
            current.PhotoAuthor = player.PhotoAuthor;
            current.PhotoLicense = player.PhotoLicense;
            current.PhotoLicenseUrl = player.PhotoLicenseUrl;
            current.PhotoSourceUrl = player.PhotoSourceUrl;
            current.FromYear = player.FromYear;
            current.ToYear = player.ToYear;
            current.CareerGames = player.CareerGames;
            current.IsAllStar = player.IsAllStar;
            current.IsWellKnown = player.IsWellKnown;
            current.DeletedAt = null;

            // Per-entity detection; ChangeTracker.DetectChanges() would rescan every tracked player each time.
            var entry = db.Entry(current);
            entry.DetectChanges();
            if (entry.State == EntityState.Modified)
            {
                changed++;
            }
        }

        return changed;
    }
}
