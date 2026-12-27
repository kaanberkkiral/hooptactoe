using HoopTacToe.Domain.Entities;

namespace HoopTacToe.Application.Abstractions.Persistence;

public interface IPlayerTeamRepository
{
    /// <summary>Players who played for both franchises (the answers that are valid for a cell).</summary>
    Task<IReadOnlyList<Player>> GetPlayersForPairAsync(int teamAId, int teamBId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Inserts new stints and widens existing ones, matched by (PlayerId, TeamId).
    /// Changes are saved by <see cref="IUnitOfWork"/>.
    /// </summary>
    /// <returns>Number of stints added.</returns>
    Task<int> UpsertManyAsync(IEnumerable<PlayerTeam> stints, CancellationToken cancellationToken = default);
}
