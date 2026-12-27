using HoopTacToe.Application.Abstractions;
using HoopTacToe.Application.Abstractions.Data;
using HoopTacToe.Application.Sync;
using HoopTacToe.Domain.Entities;

namespace HoopTacToe.Application.Tests.Sync;

public class RosterMatcherTests
{
    private const int Season = 2027;
    private const int Lal = 1, Hou = 2, Bkn = 3;

    private static readonly Team[] Teams =
    [
        new() { Id = Lal, Code = "LAL", Abbreviation = "LAL" },
        new() { Id = Hou, Code = "HOU", Abbreviation = "HOU" },
        new() { Id = Bkn, Code = "BKN", Abbreviation = "BKN", Aliases = [new TeamAlias { BbrefCode = "BRK" }, new TeamAlias { BbrefCode = "NJN" }] },
    ];

    private static readonly KnownPlayer[] Players =
    [
        new(10, "duranke01", "kevin durant", 201142, 2008, 2026, new HashSet<int> { Bkn }),
        new(11, "jamesle01", "lebron james", 2544, 2004, 2026, new HashSet<int> { Lal }),
        new(12, "jordami01", "michael jordan", 893, 1985, 2003, new HashSet<int> { Bkn }),
        new(13, "smithja01", "jason smith", null, 2008, 2016, new HashSet<int> { Lal }),
        new(14, "smithja02", "jason smith", null, 2010, 2026, new HashSet<int> { Bkn }),
        new(15, "johnsjo01", "john johnson", null, 1971, 1982, new HashSet<int> { Lal }),
        new(16, "johnsjo02", "john johnson", null, 1990, 1995, new HashSet<int> { Hou }),
        new(17, "bdl-777", "new rookie", null, 2027, 2027, new HashSet<int> { Hou }),
    ];

    [Fact]
    public void AllTimeList_AddsOnlyNewFranchisesOfRecentlyActivePlayers()
    {
        var changes = Match(AllTime(
            Player("1", "Kevin", "Durant", "HOU"),       // traded: new stint
            Player("2", "LeBron", "James", "LAL"),       // same team: nothing to do
            Player("3", "Michael", "Jordan", "HOU")));   // retired in our data: his "team" is not new

        Assert.Equal([new StintChange(10, Hou)], changes.Stints);
        Assert.Equal(3, changes.Matched);
    }

    [Fact]
    public void Namesakes_AreResolvedByRecentActivity_OrSkipped()
    {
        var changes = Match(AllTime(
            Player("4", "Jason", "Smith", "HOU"),        // only smithja02 played lately
            Player("5", "John", "Johnson", "LAL")));     // two old players: no way to tell

        Assert.Equal([new StintChange(14, Hou)], changes.Stints);
        Assert.Contains(changes.Skipped, s => s.StartsWith("John Johnson: 2 players", StringComparison.Ordinal));
    }

    [Fact]
    public void Newcomers_FromAnAllTimeList_MustBeRecentDraftees()
    {
        var changes = Match(AllTime(
            Player("100", "Cooper", "Flagg", "HOU", draft: 2025),   // drafted 2025: season 2027 − 2 → too old? (2025 < 2026)
            Player("101", "Ace", "Bailey", "BKN", draft: 2026),     // recent draftee: new player
            Player("102", "Old", "Timer", "LAL", draft: null)));    // unknown draft: may be an old player spelled differently

        Assert.Equal(["bdl-101"], changes.NewPlayers.Select(n => n.BbrefId));
        Assert.Equal(("ace bailey", Bkn), (changes.NewPlayers[0].NormalizedName, changes.NewPlayers[0].TeamId));
        Assert.Equal(2, changes.Skipped.Count(s => s.Contains("not a recent draftee", StringComparison.Ordinal)));
    }

    [Theory]
    [InlineData("Kevin", "Durant III")]   // suffix only in the source
    [InlineData("Kevin", "Durant Jr.")]
    public void NameSuffixes_DoNotHideAKnownPlayer(string first, string last)
    {
        var changes = Match(AllTime(Player("1", first, last, "HOU")));

        Assert.Equal([new StintChange(10, Hou)], changes.Stints);
        Assert.Empty(changes.NewPlayers);
    }

    [Fact]
    public void APlayerAddedByAnEarlierSync_IsFoundByItsSourceId()
    {
        var changes = Match(AllTime(Player("777", "New", "Rookie", "LAL")));

        Assert.Empty(changes.NewPlayers);
        Assert.Equal([new StintChange(17, Lal)], changes.Stints); // active this season, new franchise
    }

    [Fact]
    public void ACloseSpellingOfAKnownName_IsSkippedNotAdded()
    {
        var matcher = new FakeMatcher(("kevin durrant", "kevin durant", 95));
        var changes = RosterMatcher.Match(AllTime(Player("9", "Kevin", "Durrant", "LAL", draft: 2026)), Players, Teams, Season, matcher);

        Assert.Empty(changes.NewPlayers);
        Assert.Contains(changes.Skipped, s => s.Contains("similar to existing player 'kevin durant'", StringComparison.Ordinal));
    }

    [Fact]
    public void CurrentRosterSource_MatchesByPersonId_AndRenewsEveryStint()
    {
        var roster = new SourceRoster("nba", CurrentRosterOnly: true,
        [
            new SourcePlayer("2544", "LeBron", "James", "LAL", 2544, null),     // same team: stint renewed this season
            new SourcePlayer("201142", "Kev", "Durant", "BRK", 201142, null),   // id wins over the name; BRK is an alias of BKN
            new SourcePlayer("1642000", "Brand", "New", "HOU", 1642000, null),  // current roster: any newcomer is real
            new SourcePlayer("893", "Michael", "Jordan", null, 893, null),      // no team: ignored
        ]);

        var changes = RosterMatcher.Match(roster, Players, Teams, Season, new FakeMatcher());

        Assert.Equal([new StintChange(11, Lal), new StintChange(10, Bkn)], changes.Stints);
        Assert.Equal(("nba-1642000", 1642000), (changes.NewPlayers.Single().BbrefId, changes.NewPlayers.Single().NbaPersonId));
    }

    [Fact]
    public void UnknownTeams_AreSkipped()
    {
        var changes = Match(AllTime(Player("1", "Kevin", "Durant", "XYZ")));

        Assert.Empty(changes.Stints);
        Assert.Equal(["Kevin Durant: unknown team XYZ"], changes.Skipped);
    }

    [Theory]
    [InlineData(2026, 10, 27, 2027)]
    [InlineData(2027, 3, 1, 2027)]
    [InlineData(2027, 8, 1, 2028)]
    public void Season_IsTheEndYear_FromAugust(int year, int month, int day, int expected)
    {
        Assert.Equal(expected, DataSyncService.SeasonFor(new DateTimeOffset(year, month, day, 0, 0, 0, TimeSpan.Zero)));
    }

    private static RosterChanges Match(SourceRoster roster) => RosterMatcher.Match(roster, Players, Teams, Season, new FakeMatcher());

    private static SourceRoster AllTime(params SourcePlayer[] players) => new("bdl", CurrentRosterOnly: false, players);

    private static SourcePlayer Player(string id, string first, string last, string? team, int? draft = 2000) =>
        new(id, first, last, team, null, draft);

    private sealed class FakeMatcher(params (string Query, string Name, int Score)[] scores) : INameMatcher
    {
        public int Score(string normalizedQuery, string normalizedName) =>
            scores.FirstOrDefault(s => s.Query == normalizedQuery && s.Name == normalizedName).Score;
    }
}
