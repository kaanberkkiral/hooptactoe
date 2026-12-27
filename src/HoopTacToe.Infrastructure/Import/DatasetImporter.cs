using HoopTacToe.Application.Abstractions.Data;
using HoopTacToe.Application.Abstractions.Persistence;
using HoopTacToe.Domain.Entities;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace HoopTacToe.Infrastructure.Import;

internal sealed partial class DatasetImporter(
    IOptions<DatasetOptions> options,
    IUnitOfWork unitOfWork,
    ITeamRepository teams,
    IPlayerRepository players,
    IPlayerTeamRepository playerTeams,
    ILogger<DatasetImporter> logger) : IDatasetImporter
{
    public async Task<DatasetImportResult> ImportAsync(string folder, CancellationToken cancellationToken = default)
    {
        var dataset = DatasetReader.Read(folder, options.Value);
        LogRead(dataset.Teams.Count, dataset.Players.Count, dataset.Stints.Count, folder);

        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);

        await teams.UpsertFranchisesAsync(dataset.Teams, cancellationToken);
        var playersChanged = await players.UpsertManyAsync(dataset.Players, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        // Stints need the database ids of teams and players.
        var teamIds = (await teams.GetFranchisesAsync(cancellationToken)).ToDictionary(t => t.Code, t => t.Id, StringComparer.Ordinal);
        var playerIds = await players.GetIdsByBbrefIdAsync(cancellationToken);
        var stintsAdded = await playerTeams.UpsertManyAsync(
            dataset.Stints.Select(s => new PlayerTeam
            {
                PlayerId = playerIds[s.BbrefId],
                TeamId = teamIds[s.TeamCode],
                FromSeason = s.FromSeason,
                ToSeason = s.ToSeason,
            }),
            cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        await transaction.CommitAsync(cancellationToken);

        var result = new DatasetImportResult(
            dataset.Teams.Count,
            dataset.Players.Count,
            playersChanged,
            stintsAdded,
            dataset.Players.Count(p => p.IsWellKnown),
            dataset.Players.Count(p => p.PhotoUrl is not null),
            dataset.Players.Count(p => p.PhotoSourceUrl is not null));
        LogImported(result.Players, result.PlayersChanged, result.StintsAdded, result.WellKnownPlayers, result.PlayersWithPhoto,
            result.PlayersWithCommonsPhoto);
        return result;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Read {Teams} franchises, {Players} players and {Stints} stints from {Folder}")]
    private partial void LogRead(int teams, int players, int stints, string folder);

    [LoggerMessage(Level = LogLevel.Information,
        Message = "Import done: {Players} players ({Changed} added or changed), {StintsAdded} stints added, {WellKnown} well known, {WithPhoto} with photo ({FromCommons} from Commons)")]
    private partial void LogImported(int players, int changed, int stintsAdded, int wellKnown, int withPhoto, int fromCommons);
}
