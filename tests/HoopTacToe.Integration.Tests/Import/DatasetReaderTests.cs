using HoopTacToe.Infrastructure.Import;

namespace HoopTacToe.Integration.Tests.Import;

/// <summary>Import rules (PROJECT.md §5) on the small dataset in TestData/Dataset.</summary>
public class DatasetReaderTests
{
    private static readonly ImportedDataset Dataset = DatasetReader.Read(TestPaths.FixtureDataset, FixtureOptions());

    [Fact]
    public void Teams_AreCurrentFranchisesWithAliasSeasonsFromTheData()
    {
        Assert.Equal(["LAL", "MIA", "OKC"], Dataset.Teams.Select(t => t.Code));

        var okc = Dataset.Teams.Single(t => t.Code == "OKC");
        Assert.Equal("Oklahoma City Thunder", okc.Name);
        Assert.Equal("OKC", okc.Abbreviation);

        var seattle = okc.Aliases.Single(a => a.BbrefCode == "SEA");
        Assert.Equal(("Seattle SuperSonics", 1991, 2003), (seattle.HistoricalName, seattle.FromSeason, seattle.ToSeason));

        var thunder = okc.Aliases.Single(a => a.BbrefCode == "OKC");
        Assert.Equal((2012, 2012), (thunder.FromSeason, thunder.ToSeason));
    }

    [Fact]
    public void Players_WithoutCurrentFranchiseStint_AreDropped()
    {
        // gatesfr01 played only for a defunct team, abaonly01 only in the ABA.
        Assert.Equal(["benchgu01", "dragigo01", "paytoga01", "rolepl01"], Dataset.Players.Select(p => p.BbrefId));
    }

    [Fact]
    public void Stints_MapHistoricalCodes_AndSkipAggregateRows()
    {
        var payton = Dataset.Stints.Where(s => s.BbrefId == "paytoga01").ToList();

        Assert.Equal(
            [("LAL", 2004, 2004), ("MIA", 2006, 2006), ("OKC", 1991, 2003)],
            payton.Select(s => (s.TeamCode, s.FromSeason, s.ToSeason)));
    }

    [Fact]
    public void CareerGames_CountNbaRowsOnly_WithoutAggregates()
    {
        Assert.Equal(82 + 52 + 82 + 81, Player("paytoga01").CareerGames); // 2TM row skipped
        Assert.Equal(300, Player("dragigo01").CareerGames); // ABA row skipped
        Assert.Equal(10, Player("benchgu01").CareerGames); // "NA" counts as 0
    }

    [Fact]
    public void WellKnown_IsAllStarOrEnoughGames()
    {
        Assert.True(Player("paytoga01").IsWellKnown); // NBA All-Star
        Assert.True(Player("dragigo01").IsAllStar); // replaced selection counts
        Assert.True(Player("benchgu01").IsAllStar); // ABA selection counts
        Assert.False(Player("rolepl01").IsWellKnown); // 499 games, threshold 500
    }

    [Fact]
    public void Players_GetNamesYearsAndPhotos()
    {
        var dragic = Player("dragigo01");
        Assert.Equal(("Goran Dragić", "goran dragic"), (dragic.FullName, dragic.NormalizedName));
        Assert.Equal((2009, 2021), (dragic.FromYear, dragic.ToYear));
        Assert.Equal(201609, dragic.NbaPersonId);
        Assert.Null(Player("rolepl01").NbaPersonId);
    }

    [Fact]
    public void Photos_PreferTheNbaHeadshot_ThenCommonsWithAttribution()
    {
        var payton = Player("paytoga01"); // CDN headshot wins over the Commons row
        Assert.Equal("https://cdn.example.test/56.png", payton.PhotoUrl);
        Assert.Null(payton.PhotoAuthor);
        Assert.Null(payton.PhotoSourceUrl);

        var dragic = Player("dragigo01"); // mapped but the CDN has no headshot
        Assert.Equal(
            ("https://upload.example.test/dragic.jpg", "Jane Doe, Flickr", "CC BY-SA 2.0", "https://creativecommons.org/licenses/by-sa/2.0"),
            (dragic.PhotoUrl, dragic.PhotoAuthor, dragic.PhotoLicense, dragic.PhotoLicenseUrl));
        Assert.Equal("https://commons.example.test/wiki/File:Goran_Dragi%C4%87.jpg", dragic.PhotoSourceUrl);

        var role = Player("rolepl01"); // not mapped to NBA.com at all
        Assert.Equal(("Public domain", null), (role.PhotoLicense, role.PhotoLicenseUrl));

        Assert.Null(Player("benchgu01").PhotoUrl); // in neither source
    }

    internal static DatasetOptions FixtureOptions() => new()
    {
        FranchiseMappingPath = Path.Combine(TestPaths.FixtureDataset, "franchise_mapping.csv"),
        PersonMapPath = Path.Combine(TestPaths.FixtureDataset, "nba_person_map.csv"),
        CommonsPhotosPath = Path.Combine(TestPaths.FixtureDataset, "commons_photos.csv"),
        PhotoUrlTemplate = "https://cdn.example.test/{0}.png",
        WellKnownMinCareerGames = 500,
    };

    private static Domain.Entities.Player Player(string bbrefId) => Dataset.Players.Single(p => p.BbrefId == bbrefId);
}
