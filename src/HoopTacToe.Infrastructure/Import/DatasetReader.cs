using System.Globalization;
using System.Text.RegularExpressions;
using CsvHelper;
using CsvHelper.Configuration;
using HoopTacToe.Application.Players;
using HoopTacToe.Domain.Entities;

namespace HoopTacToe.Infrastructure.Import;

/// <summary>A player's seasons with one franchise, before database ids exist.</summary>
public sealed record ImportedStint(string BbrefId, string TeamCode, int FromSeason, int ToSeason);

/// <summary>The dataset in memory: franchises with aliases, players and stints.</summary>
public sealed record ImportedDataset(IReadOnlyList<Team> Teams, IReadOnlyList<Player> Players, IReadOnlyList<ImportedStint> Stints);

/// <summary>
/// Reads and aggregates the CSV files (PROJECT.md §5). Pure: no database access, so the rules are unit-testable.
/// <list type="bullet">
/// <item>Only NBA and BAA rows; ABA rows are dropped. Aggregate rows (2TM … 5TM, TOT) are skipped.</item>
/// <item>Team codes are mapped to the 30 franchises; stints with defunct teams are ignored.</item>
/// <item>Only players with at least one stint for a current franchise are kept.</item>
/// <item>All-Star: any selection in the file (NBA or ABA, replaced selections count).</item>
/// <item>Photo: NBA CDN headshot first; otherwise a Wikimedia Commons photo with its attribution.</item>
/// </list>
/// </summary>
public static partial class DatasetReader
{
    public const string SeasonInfoFile = "Player Season Info.csv";
    public const string CareerInfoFile = "Player Career Info.csv";
    public const string AllStarFile = "All-Star Selections.csv";
    public const string TotalsFile = "Player Totals.csv";

    private static readonly CsvConfiguration CsvConfig = new(CultureInfo.InvariantCulture)
    {
        DetectColumnCountChanges = false,
        MissingFieldFound = null,
    };

    public static ImportedDataset Read(string folder, DatasetOptions options)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        ArgumentNullException.ThrowIfNull(options);

        folder = DatasetPaths.Resolve(folder);
        var personMapPath = DatasetPaths.Resolve(options.PersonMapPath);

        // br code → (franchise code, historical name); franchise code → franchise name.
        var codeToFranchise = new Dictionary<string, (string Franchise, string HistoricalName)>(StringComparer.Ordinal);
        var franchiseNames = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var row in ReadRows(DatasetPaths.Resolve(options.FranchiseMappingPath)))
        {
            var franchise = row["franchise_code"];
            if (string.IsNullOrWhiteSpace(franchise))
            {
                continue; // defunct team
            }

            codeToFranchise[row["br_abbreviation"]] = (franchise, row["historical_name"]);
            franchiseNames[franchise] = row["franchise_name"];
        }

        var codeSeasons = new Dictionary<string, (int From, int To)>(StringComparer.Ordinal);
        var playerSeasons = new Dictionary<string, (int From, int To)>(StringComparer.Ordinal);
        var stints = new Dictionary<(string BbrefId, string Team), (int From, int To)>();
        var seasonNames = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (var row in ReadRows(Path.Combine(folder, SeasonInfoFile)))
        {
            if (!IsNbaRow(row) || IsAggregate(row["team"]))
            {
                continue;
            }

            var season = int.Parse(row["season"], CultureInfo.InvariantCulture);
            var playerId = row["player_id"];
            seasonNames[playerId] = row["player"];
            playerSeasons[playerId] = Widen(playerSeasons, playerId, season);

            if (codeToFranchise.TryGetValue(row["team"], out var mapped))
            {
                codeSeasons[row["team"]] = Widen(codeSeasons, row["team"], season);
                stints[(playerId, mapped.Franchise)] = Widen(stints, (playerId, mapped.Franchise), season);
            }
        }

        var games = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var row in ReadRows(Path.Combine(folder, TotalsFile)))
        {
            if (IsNbaRow(row) && !IsAggregate(row["team"])
                && int.TryParse(row["g"], NumberStyles.Integer, CultureInfo.InvariantCulture, out var g))
            {
                games[row["player_id"]] = games.GetValueOrDefault(row["player_id"]) + g;
            }
        }

        var allStars = ReadRows(Path.Combine(folder, AllStarFile))
            .Select(row => row["player_id"])
            .ToHashSet(StringComparer.Ordinal);

        var careerNames = ReadRows(Path.Combine(folder, CareerInfoFile))
            .ToDictionary(row => row["player_id"], row => row["player"], StringComparer.Ordinal);

        var personIds = new Dictionary<string, (int PersonId, bool HasPhoto)>(StringComparer.Ordinal);
        if (File.Exists(personMapPath))
        {
            foreach (var row in ReadRows(personMapPath))
            {
                personIds[row["bbref_id"]] = (
                    int.Parse(row["nba_person_id"], CultureInfo.InvariantCulture),
                    bool.Parse(row["has_photo"]));
            }
        }

        var commonsPhotos = new Dictionary<string, CommonsPhoto>(StringComparer.Ordinal);
        var commonsPhotosPath = DatasetPaths.Resolve(options.CommonsPhotosPath);
        if (File.Exists(commonsPhotosPath))
        {
            foreach (var row in ReadRows(commonsPhotosPath))
            {
                commonsPhotos[row["bbref_id"]] = new CommonsPhoto(
                    row["photo_url"], row["author"], row["license"], NullIfEmpty(row["license_url"]), row["source_url"]);
            }
        }

        var teams = franchiseNames
            .Select(kv => new Team
            {
                Code = kv.Key,
                Name = kv.Value,
                Abbreviation = kv.Key,
                Aliases = codeToFranchise
                    .Where(c => c.Value.Franchise == kv.Key)
                    .OrderBy(c => c.Key, StringComparer.Ordinal)
                    .Select(c => new TeamAlias
                    {
                        BbrefCode = c.Key,
                        HistoricalName = c.Value.HistoricalName,
                        FromSeason = codeSeasons.TryGetValue(c.Key, out var s) ? s.From : null,
                        ToSeason = codeSeasons.TryGetValue(c.Key, out s) ? s.To : null,
                    })
                    .ToList(),
            })
            .ToList();

        var playerIds = stints.Keys.Select(k => k.BbrefId).ToHashSet(StringComparer.Ordinal);
        var players = playerIds
            .Order(StringComparer.Ordinal)
            .Select(id =>
            {
                var name = careerNames.GetValueOrDefault(id) ?? seasonNames[id];
                var careerGames = games.GetValueOrDefault(id);
                var isAllStar = allStars.Contains(id);
                var person = personIds.TryGetValue(id, out var p) ? p : default((int PersonId, bool HasPhoto)?);
                var hasHeadshot = person is { HasPhoto: true };
                var commons = hasHeadshot ? null : commonsPhotos.GetValueOrDefault(id);
                return new Player
                {
                    BbrefId = id,
                    NbaPersonId = person?.PersonId,
                    FullName = name,
                    NormalizedName = NameNormalizer.Normalize(name),
                    PhotoUrl = hasHeadshot
                        ? string.Format(CultureInfo.InvariantCulture, options.PhotoUrlTemplate, person!.Value.PersonId)
                        : commons?.PhotoUrl,
                    PhotoAuthor = commons?.Author,
                    PhotoLicense = commons?.License,
                    PhotoLicenseUrl = commons?.LicenseUrl,
                    PhotoSourceUrl = commons?.SourceUrl,
                    FromYear = playerSeasons[id].From,
                    ToYear = playerSeasons[id].To,
                    CareerGames = careerGames,
                    IsAllStar = isAllStar,
                    IsWellKnown = isAllStar || careerGames >= options.WellKnownMinCareerGames,
                };
            })
            .ToList();

        var importedStints = stints
            .OrderBy(kv => kv.Key.BbrefId, StringComparer.Ordinal)
            .ThenBy(kv => kv.Key.Team, StringComparer.Ordinal)
            .Select(kv => new ImportedStint(kv.Key.BbrefId, kv.Key.Team, kv.Value.From, kv.Value.To))
            .ToList();

        return new ImportedDataset(teams, players, importedStints);
    }

    private sealed record CommonsPhoto(string PhotoUrl, string Author, string License, string? LicenseUrl, string SourceUrl);

    private static string? NullIfEmpty(string value) => string.IsNullOrWhiteSpace(value) ? null : value;

    private static bool IsNbaRow(IReadOnlyDictionary<string, string> row) => row["lg"] is "NBA" or "BAA";

    private static bool IsAggregate(string team) => team == "TOT" || AggregateTeam().IsMatch(team);

    private static (int From, int To) Widen<TKey>(Dictionary<TKey, (int From, int To)> spans, TKey key, int season)
        where TKey : notnull =>
        spans.TryGetValue(key, out var span) ? (Math.Min(span.From, season), Math.Max(span.To, season)) : (season, season);

    private static List<IReadOnlyDictionary<string, string>> ReadRows(string path)
    {
        using var reader = new StreamReader(path);
        using var csv = new CsvReader(reader, CsvConfig);

        csv.Read();
        csv.ReadHeader();
        var header = csv.HeaderRecord ?? throw new InvalidDataException($"'{path}' has no header row.");

        var rows = new List<IReadOnlyDictionary<string, string>>();
        while (csv.Read())
        {
            var row = new Dictionary<string, string>(header.Length, StringComparer.Ordinal);
            for (var i = 0; i < header.Length; i++)
            {
                row[header[i]] = csv.GetField(i) ?? string.Empty;
            }

            rows.Add(row);
        }

        return rows;
    }

    [GeneratedRegex(@"^\d+TM$")]
    private static partial Regex AggregateTeam();
}
