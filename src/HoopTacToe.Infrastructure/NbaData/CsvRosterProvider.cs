using System.Globalization;
using CsvHelper;
using CsvHelper.Configuration;
using HoopTacToe.Application.Abstractions.Data;
using HoopTacToe.Infrastructure.Import;
using Microsoft.Extensions.Options;

namespace HoopTacToe.Infrastructure.NbaData;

/// <summary>Fallback source settings (section <c>CurrentSeasonCsv</c>).</summary>
public sealed class CurrentSeasonCsvOptions
{
    public const string SectionName = "CurrentSeasonCsv";

    /// <summary>Written by tools/build_current_season.py (nba_api CommonAllPlayers, current season only).</summary>
    public string Path { get; set; } = "data/current_season.csv";
}

/// <summary>
/// Current rosters from a CSV made locally with nba_api: every row plays this season and carries the NBA.com person
/// id, which the person map already links to Basketball-Reference ids, so matching is exact.
/// Columns: nba_person_id, first_name, last_name, team_abbreviation.
/// </summary>
internal sealed class CsvRosterProvider(IOptions<CurrentSeasonCsvOptions> options) : INbaDataProvider
{
    public const string Source = "nba";

    public Task<SourceRoster> GetPlayersAsync(CancellationToken cancellationToken = default)
    {
        var path = DatasetPaths.Resolve(options.Value.Path);
        if (!File.Exists(path))
        {
            throw new FileNotFoundException($"Current-season CSV not found: {path}. Run tools/build_current_season.py.", path);
        }

        using var reader = new StreamReader(path);
        using var csv = new CsvReader(reader, new CsvConfiguration(CultureInfo.InvariantCulture) { MissingFieldFound = null });
        var players = new List<SourcePlayer>();
        csv.Read();
        csv.ReadHeader();
        while (csv.Read())
        {
            var personId = csv.GetField<int>("nba_person_id");
            var team = csv.GetField("team_abbreviation");
            players.Add(new SourcePlayer(
                personId.ToString(CultureInfo.InvariantCulture),
                csv.GetField("first_name") ?? string.Empty,
                csv.GetField("last_name") ?? string.Empty,
                string.IsNullOrWhiteSpace(team) ? null : team,
                personId,
                null));
        }

        return Task.FromResult(new SourceRoster(Source, CurrentRosterOnly: true, players));
    }
}
