using HoopTacToe.Application.Abstractions.Persistence;
using HoopTacToe.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace HoopTacToe.Persistence.Repositories;

internal sealed class PlayerTeamRepository(HoopTacToeDbContext db) : IPlayerTeamRepository
{
    private const int LookupBatchSize = 1000;

    public async Task<IReadOnlyList<Player>> GetPlayersForPairAsync(int teamAId, int teamBId, CancellationToken cancellationToken = default) =>
        await db.Players
            .AsNoTracking()
            .Where(p => p.PlayerTeams.Any(pt => pt.TeamId == teamAId)
                        && p.PlayerTeams.Any(pt => pt.TeamId == teamBId))
            .OrderBy(p => p.FullName)
            .ToListAsync(cancellationToken);

    public async Task<int> UpsertManyAsync(IEnumerable<PlayerTeam> stints, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stints);

        // Merge duplicates of the same (player, franchise) into one stint spanning all seasons.
        var incoming = stints
            .GroupBy(s => (s.PlayerId, s.TeamId))
            .Select(g => new PlayerTeam
            {
                PlayerId = g.Key.PlayerId,
                TeamId = g.Key.TeamId,
                FromSeason = g.Min(s => s.FromSeason),
                ToSeason = g.Max(s => s.ToSeason),
            })
            .ToList();

        var existing = new Dictionary<(int PlayerId, int TeamId), PlayerTeam>();
        foreach (var batch in incoming.Select(s => s.PlayerId).Distinct().Chunk(LookupBatchSize))
        {
            var found = await db.PlayerTeams
                .IgnoreQueryFilters()
                .Where(pt => batch.Contains(pt.PlayerId))
                .ToListAsync(cancellationToken);

            foreach (var stint in found)
            {
                existing[(stint.PlayerId, stint.TeamId)] = stint;
            }
        }

        var added = 0;
        foreach (var stint in incoming)
        {
            if (!existing.TryGetValue((stint.PlayerId, stint.TeamId), out var current))
            {
                db.PlayerTeams.Add(stint);
                added++;
                continue;
            }

            current.FromSeason = Math.Min(current.FromSeason, stint.FromSeason);
            current.ToSeason = Math.Max(current.ToSeason, stint.ToSeason);
            current.DeletedAt = null;
        }

        return added;
    }
}
