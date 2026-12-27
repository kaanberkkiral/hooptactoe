namespace HoopTacToe.Application.Abstractions.Data;

/// <summary>Imports the historical NBA dataset (Basketball-Reference based CSV files) into the database.</summary>
public interface IDatasetImporter
{
    /// <summary>
    /// Reads Player Season Info, Player Career Info, All-Star Selections and Player Totals from <paramref name="folder"/>
    /// and upserts teams, aliases, players and stints in one transaction. Safe to run again.
    /// </summary>
    Task<DatasetImportResult> ImportAsync(string folder, CancellationToken cancellationToken = default);
}

/// <param name="Teams">Franchises in the import.</param>
/// <param name="Players">Players in the import (with at least one stint for a current franchise).</param>
/// <param name="PlayersChanged">Players added or changed in the database.</param>
/// <param name="StintsAdded">PlayerTeams rows added.</param>
/// <param name="WellKnownPlayers">Players flagged as well known.</param>
/// <param name="PlayersWithPhoto">Players that have a photo (NBA CDN headshot or Wikimedia Commons).</param>
/// <param name="PlayersWithCommonsPhoto">Players whose photo comes from Wikimedia Commons.</param>
public sealed record DatasetImportResult(
    int Teams,
    int Players,
    int PlayersChanged,
    int StintsAdded,
    int WellKnownPlayers,
    int PlayersWithPhoto,
    int PlayersWithCommonsPhoto);
