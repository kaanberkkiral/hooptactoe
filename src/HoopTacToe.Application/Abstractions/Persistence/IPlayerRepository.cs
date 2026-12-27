using HoopTacToe.Domain.Entities;

namespace HoopTacToe.Application.Abstractions.Persistence;

public interface IPlayerRepository
{
    /// <summary>All players with their franchise stints (used to build the in-memory index).</summary>
    Task<IReadOnlyList<Player>> GetAllWithFranchisesAsync(CancellationToken cancellationToken = default);

    /// <summary>Well-known players that have a photo (Easy mode targets).</summary>
    Task<IReadOnlyList<Player>> GetWellKnownWithPhotoAsync(CancellationToken cancellationToken = default);

    /// <summary>Database id of every stored player by <see cref="Player.BbrefId"/>.</summary>
    Task<IReadOnlyDictionary<string, int>> GetIdsByBbrefIdAsync(CancellationToken cancellationToken = default);

    /// <summary>Sets <see cref="Player.ToYear"/> to <paramref name="season"/> where it is earlier (executed at once, joins the transaction).</summary>
    Task<int> ExtendCareersAsync(IReadOnlyCollection<int> playerIds, int season, CancellationToken cancellationToken = default);

    /// <summary>
    /// Inserts new players and updates existing ones, matched by <see cref="Player.BbrefId"/>.
    /// Soft-deleted players are restored. Changes are saved by <see cref="IUnitOfWork"/>.
    /// </summary>
    /// <returns>Number of players added or changed.</returns>
    Task<int> UpsertManyAsync(IEnumerable<Player> players, CancellationToken cancellationToken = default);
}
