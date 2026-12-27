using HoopTacToe.Domain.Entities;

namespace HoopTacToe.Application.Players;

/// <summary>Attribution of a Wikimedia Commons photo; must be shown next to it (null for NBA CDN headshots).</summary>
public sealed record PhotoCredit(string Author, string License, string? LicenseUrl, string SourceUrl);

/// <summary>A player as the game engine needs it, without database tracking.</summary>
public sealed record IndexedPlayer(
    int Id,
    string FullName,
    string NormalizedName,
    bool IsWellKnown,
    string? PhotoUrl,
    int FromYear,
    int ToYear,
    IReadOnlySet<int> TeamIds,
    PhotoCredit? PhotoCredit = null)
{
    public bool HasPhoto => PhotoUrl is not null;
}

/// <summary>Players who played for both franchises of a pair (the valid answers for a cell).</summary>
public sealed record FranchisePair(int TeamAId, int TeamBId, IReadOnlyList<int> PlayerIds, int WellKnownCount, int WellKnownWithPhotoCount);

/// <summary>
/// Immutable in-memory snapshot of the NBA reference data, built once at start-up (and after each sync),
/// so gameplay never queries the database for validation.
/// </summary>
public sealed class PlayerIndex
{
    private readonly Dictionary<int, IndexedPlayer> players;
    private readonly Dictionary<(int, int), FranchisePair> pairs;
    private readonly Dictionary<string, IReadOnlyList<IndexedPlayer>> byName;

    private PlayerIndex(IReadOnlyList<Team> teams, Dictionary<int, IndexedPlayer> players, Dictionary<(int, int), FranchisePair> pairs)
    {
        Teams = teams;
        this.players = players;
        this.pairs = pairs;
        byName = players.Values
            .GroupBy(p => p.NormalizedName, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<IndexedPlayer>)g.OrderBy(p => p.Id).ToArray(), StringComparer.Ordinal);
    }

    public static PlayerIndex Empty { get; } = new([], [], []);

    public IReadOnlyList<Team> Teams { get; }

    public IReadOnlyCollection<IndexedPlayer> Players => players.Values;

    public IReadOnlyCollection<FranchisePair> Pairs => pairs.Values;

    /// <summary>Distinct normalized names; namesakes share one entry.</summary>
    public IReadOnlyCollection<string> Names => byName.Keys;

    public bool IsLoaded => players.Count > 0;

    public static PlayerIndex Build(IReadOnlyList<Team> teams, IEnumerable<Player> players)
    {
        ArgumentNullException.ThrowIfNull(teams);
        ArgumentNullException.ThrowIfNull(players);

        var indexed = players.ToDictionary(
            p => p.Id,
            p => new IndexedPlayer(
                p.Id,
                p.FullName,
                p.NormalizedName,
                p.IsWellKnown,
                p.PhotoUrl,
                p.FromYear,
                p.ToYear,
                p.PlayerTeams.Select(pt => pt.TeamId).ToHashSet(),
                p.PhotoSourceUrl is null ? null : new PhotoCredit(p.PhotoAuthor ?? "Unknown author", p.PhotoLicense ?? "", p.PhotoLicenseUrl, p.PhotoSourceUrl)));

        var members = new Dictionary<(int, int), List<IndexedPlayer>>();
        foreach (var player in indexed.Values)
        {
            var teamIds = player.TeamIds.Order().ToArray();
            for (var i = 0; i < teamIds.Length; i++)
            {
                for (var j = i + 1; j < teamIds.Length; j++)
                {
                    var key = (teamIds[i], teamIds[j]);
                    if (!members.TryGetValue(key, out var list))
                    {
                        members[key] = list = [];
                    }

                    list.Add(player);
                }
            }
        }

        var pairs = members.ToDictionary(
            kv => kv.Key,
            kv => new FranchisePair(
                kv.Key.Item1,
                kv.Key.Item2,
                kv.Value.Select(p => p.Id).Order().ToArray(),
                kv.Value.Count(p => p.IsWellKnown),
                kv.Value.Count(p => p.IsWellKnown && p.HasPhoto)));

        return new PlayerIndex(teams, indexed, pairs);
    }

    public IndexedPlayer? GetPlayer(int playerId) => players.GetValueOrDefault(playerId);

    /// <summary>All players with this normalized name (namesakes), ordered by id; empty if none.</summary>
    public IReadOnlyList<IndexedPlayer> GetPlayersByName(string normalizedName) =>
        byName.GetValueOrDefault(normalizedName) ?? [];

    /// <summary>The pair of two franchises in either order, or null if no player played for both.</summary>
    public FranchisePair? GetPair(int teamAId, int teamBId) =>
        pairs.GetValueOrDefault(teamAId < teamBId ? (teamAId, teamBId) : (teamBId, teamAId));

    /// <summary>True if the player played for both franchises (the answer rule of every cell).</summary>
    public bool PlayedForBoth(int playerId, int teamAId, int teamBId) =>
        players.TryGetValue(playerId, out var player) && player.TeamIds.Contains(teamAId) && player.TeamIds.Contains(teamBId);
}
