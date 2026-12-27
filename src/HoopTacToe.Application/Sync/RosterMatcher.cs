using HoopTacToe.Application.Abstractions;
using HoopTacToe.Application.Abstractions.Data;
using HoopTacToe.Application.Players;
using HoopTacToe.Domain.Entities;

namespace HoopTacToe.Application.Sync;

/// <summary>A stored player as the matcher needs him.</summary>
public sealed record KnownPlayer(int Id, string BbrefId, string NormalizedName, int? NbaPersonId, int FromYear, int ToYear, IReadOnlySet<int> TeamIds);

/// <summary>A franchise stint to add or widen for this season.</summary>
public sealed record StintChange(int PlayerId, int TeamId);

/// <summary>A player who is not in the dataset yet (rookie or new signing).</summary>
public sealed record NewPlayer(string BbrefId, string FullName, string NormalizedName, int? NbaPersonId, int TeamId);

/// <summary>What one sync would change, plus what it skipped (for the log).</summary>
public sealed record RosterChanges(
    IReadOnlyList<StintChange> Stints,
    IReadOnlyList<NewPlayer> NewPlayers,
    IReadOnlyList<string> Skipped,
    int Matched);

/// <summary>
/// Matches source players to stored players and decides what changes (PROJECT.md §5, current season). Pure, so the
/// rules are unit-tested. A wrong stint would make a wrong answer valid, so anything uncertain is skipped:
/// <list type="bullet">
/// <item>Match by NBA.com person id, then by the id a previous sync gave a new player, then by exact normalized
/// name among players active last season (or a unique name overall). Several candidates → skipped.</item>
/// <item>A source that lists all players ever (BALLDONTLIE free tier) cannot say who plays now, so only players
/// active last season or this one get stints, and only for a franchise they have not played for.</item>
/// <item>A name nobody has, not even closely, is a new player; a close spelling of an existing name is skipped.
/// From an all-time list only players drafted in the last two drafts count as new.</item>
/// </list>
/// </summary>
public static partial class RosterMatcher
{
    public static RosterChanges Match(
        SourceRoster roster,
        IReadOnlyList<KnownPlayer> players,
        IReadOnlyList<Team> franchises,
        int season,
        INameMatcher nameMatcher,
        int closeNameScore = 90)
    {
        ArgumentNullException.ThrowIfNull(roster);
        ArgumentNullException.ThrowIfNull(players);
        ArgumentNullException.ThrowIfNull(franchises);
        ArgumentNullException.ThrowIfNull(nameMatcher);

        var teamByCode = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var team in franchises)
        {
            teamByCode.TryAdd(team.Abbreviation, team.Id);
            teamByCode.TryAdd(team.Code, team.Id);
            foreach (var alias in team.Aliases)
            {
                teamByCode.TryAdd(alias.BbrefCode, team.Id);
            }
        }

        var byPersonId = players.Where(p => p.NbaPersonId is not null).GroupBy(p => p.NbaPersonId!.Value).ToDictionary(g => g.Key, g => g.ToList());
        var byBbrefId = players.ToDictionary(p => p.BbrefId, StringComparer.Ordinal);
        var byName = players.GroupBy(p => p.NormalizedName, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.ToList(), StringComparer.Ordinal);
        var byShortName = players.GroupBy(p => WithoutSuffix(p.NormalizedName), StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.ToList(), StringComparer.Ordinal);
        // "Active lately" = played last season or this one; relative to the synced season, so players a sync added
        // this season do not make everyone else look retired.
        var activeSince = season - 1;

        var stints = new List<StintChange>();
        var newPlayers = new List<NewPlayer>();
        var skipped = new List<string>();
        var matched = 0;

        foreach (var source in roster.Players)
        {
            if (source.TeamAbbreviation is not { Length: > 0 } code)
            {
                continue; // free agent, retired or unknown
            }

            if (!teamByCode.TryGetValue(code, out var teamId))
            {
                skipped.Add($"{source.FullName}: unknown team {code}");
                continue;
            }

            var name = NameNormalizer.Normalize(source.FullName);
            var syntheticId = SyntheticId(roster.Source, source);
            var (player, reason) = Find(source, name, syntheticId);
            if (player is null)
            {
                if (reason is not null)
                {
                    skipped.Add($"{source.FullName}: {reason}");
                }
                else if (!roster.CurrentRosterOnly && !(source.DraftYear >= season - 1))
                {
                    // An all-time list cannot tell a newcomer from an old player spelled differently: only recent draftees.
                    skipped.Add($"{source.FullName}: not in the data and not a recent draftee");
                }
                else if (newPlayers.All(n => n.BbrefId != syntheticId))
                {
                    newPlayers.Add(new NewPlayer(syntheticId, source.FullName, name, source.NbaPersonId, teamId));
                }

                continue;
            }

            matched++;
            var activeLately = roster.CurrentRosterOnly || player.ToYear >= activeSince;
            if (!activeLately)
            {
                continue; // retired in our data: the source's "team" is his last team, not a new one
            }

            if (roster.CurrentRosterOnly || !player.TeamIds.Contains(teamId))
            {
                stints.Add(new StintChange(player.Id, teamId));
            }
        }

        return new RosterChanges(stints, newPlayers, skipped, matched);

        (KnownPlayer? Player, string? Reason) Find(SourcePlayer source, string name, string syntheticId)
        {
            if (source.NbaPersonId is { } personId && byPersonId.TryGetValue(personId, out var withId))
            {
                return withId.Count == 1 ? (withId[0], null) : (null, "several players with this NBA.com id");
            }

            if (byBbrefId.TryGetValue(syntheticId, out var earlier))
            {
                return (earlier, null);
            }

            // Exact name, then without a Jr./Sr./II–V suffix ("Robert Williams III" is "Robert Williams" in the data).
            if (byName.TryGetValue(name, out var namesakes) || byShortName.TryGetValue(WithoutSuffix(name), out namesakes))
            {
                var recent = namesakes.Where(p => p.ToYear >= activeSince).ToList();
                return recent.Count == 1 ? (recent[0], null)
                    : namesakes.Count == 1 ? (namesakes[0], null)
                    : (null, $"{namesakes.Count} players with this name");
            }

            // Not in the data: a newcomer, unless it is a different spelling of someone we know.
            var close = byName.Keys.FirstOrDefault(n => nameMatcher.ScoreAtLeast(name, n, closeNameScore) >= closeNameScore);
            return close is null ? (null, null) : (null, $"similar to existing player '{close}'");
        }
    }

    /// <summary>"robert williams iii" → "robert williams"; names are already normalized.</summary>
    internal static string WithoutSuffix(string normalizedName) => Suffix().Replace(normalizedName, string.Empty);

    [System.Text.RegularExpressions.GeneratedRegex(@"\s+(jr|sr|ii|iii|iv|v)$")]
    private static partial System.Text.RegularExpressions.Regex Suffix();

    /// <summary>Stable id for a player the dataset does not have, e.g. "bdl-1234" or "nba-1641705".</summary>
    public static string SyntheticId(string source, SourcePlayer player) =>
        player.NbaPersonId is { } personId ? $"nba-{personId}" : $"{source}-{player.SourceId}";
}
