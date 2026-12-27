using HoopTacToe.Domain.Entities;

namespace HoopTacToe.Application.Abstractions.Persistence;

public interface ITeamRepository
{
    /// <summary>The current franchises, ordered by code.</summary>
    Task<IReadOnlyList<Team>> GetFranchisesAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Maps a Basketball-Reference team code used in <paramref name="season"/> (season end year) to its franchise,
    /// or null for unknown or defunct teams.
    /// </summary>
    Task<Team?> ResolveHistoricalCodeAsync(string code, int season, CancellationToken cancellationToken = default);

    /// <summary>
    /// Inserts or updates franchises matched by <see cref="Team.Code"/> and their aliases matched by
    /// <see cref="TeamAlias.BbrefCode"/>. Changes are saved by <see cref="IUnitOfWork"/>.
    /// </summary>
    /// <returns>Number of teams and aliases added or changed.</returns>
    Task<int> UpsertFranchisesAsync(IEnumerable<Team> teams, CancellationToken cancellationToken = default);
}
