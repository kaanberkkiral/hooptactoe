using HoopTacToe.Application.Abstractions.Persistence;
using HoopTacToe.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace HoopTacToe.Persistence.Repositories;

internal sealed class TeamRepository(HoopTacToeDbContext db) : ITeamRepository
{
    public async Task<IReadOnlyList<Team>> GetFranchisesAsync(CancellationToken cancellationToken = default) =>
        await db.Teams
            .AsNoTracking()
            .OrderBy(t => t.Code)
            .ToListAsync(cancellationToken);

    public async Task<Team?> ResolveHistoricalCodeAsync(string code, int season, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);

        // Open-ended season bounds mean "always"; when several aliases fit, the one with the tightest range wins.
        return await db.TeamAliases
            .AsNoTracking()
            .Where(a => a.BbrefCode == code
                        && (a.FromSeason == null || a.FromSeason <= season)
                        && (a.ToSeason == null || a.ToSeason >= season))
            .OrderByDescending(a => a.FromSeason.HasValue)
            .ThenByDescending(a => a.ToSeason.HasValue)
            .Select(a => a.Team)
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<int> UpsertFranchisesAsync(IEnumerable<Team> teams, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(teams);

        // Small reference table (30 teams, ~70 aliases): load everything once.
        var existing = await db.Teams
            .IgnoreQueryFilters()
            .Include(t => t.Aliases)
            .ToDictionaryAsync(t => t.Code, StringComparer.Ordinal, cancellationToken);
        var existingAliases = existing.Values
            .SelectMany(t => t.Aliases)
            .ToDictionary(a => a.BbrefCode, StringComparer.Ordinal);

        var changed = 0;
        foreach (var team in teams)
        {
            if (!existing.TryGetValue(team.Code, out var current))
            {
                current = new Team { Code = team.Code, Name = team.Name, Abbreviation = team.Abbreviation };
                db.Teams.Add(current);
                existing[team.Code] = current;
                changed++;
            }
            else if (current.Name != team.Name || current.Abbreviation != team.Abbreviation || current.DeletedAt is not null)
            {
                current.Name = team.Name;
                current.Abbreviation = team.Abbreviation;
                current.DeletedAt = null;
                changed++;
            }

            foreach (var alias in team.Aliases)
            {
                if (!existingAliases.TryGetValue(alias.BbrefCode, out var currentAlias))
                {
                    currentAlias = new TeamAlias { BbrefCode = alias.BbrefCode };
                    current.Aliases.Add(currentAlias);
                    existingAliases[alias.BbrefCode] = currentAlias;
                    changed++;
                }
                else if (currentAlias.Team != current || currentAlias.HistoricalName != alias.HistoricalName
                         || currentAlias.FromSeason != alias.FromSeason || currentAlias.ToSeason != alias.ToSeason
                         || currentAlias.DeletedAt is not null)
                {
                    changed++;
                }
                else
                {
                    continue;
                }

                currentAlias.Team = current;
                currentAlias.HistoricalName = alias.HistoricalName;
                currentAlias.FromSeason = alias.FromSeason;
                currentAlias.ToSeason = alias.ToSeason;
                currentAlias.DeletedAt = null;
            }
        }

        return changed;
    }
}
