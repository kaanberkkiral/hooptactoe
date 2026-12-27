using HoopTacToe.Infrastructure.NbaData;
using Microsoft.Extensions.Options;

namespace HoopTacToe.Integration.Tests.Sync;

public class CsvRosterProviderTests
{
    [Fact]
    [Trait("Category", "NFR-S2")]
    public async Task ReadsTheNbaApiCsv_AsACurrentRoster()
    {
        var path = Path.Combine(Path.GetTempPath(), $"current_season_{Guid.NewGuid():N}.csv");
        await File.WriteAllTextAsync(path, """
            nba_person_id,first_name,last_name,team_abbreviation
            2544,LeBron,James,PHI
            1630173,Free,Agent,
            """);
        try
        {
            var roster = await new CsvRosterProvider(Options.Create(new CurrentSeasonCsvOptions { Path = path })).GetPlayersAsync();

            Assert.Equal(("nba", true), (roster.Source, roster.CurrentRosterOnly));
            Assert.Equal([("LeBron James", "PHI", 2544), ("Free Agent", null, 1630173)],
                roster.Players.Select(p => (p.FullName, p.TeamAbbreviation, p.NbaPersonId!.Value)));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task AMissingFile_SaysHowToMakeIt()
    {
        var provider = new CsvRosterProvider(Options.Create(new CurrentSeasonCsvOptions { Path = "no/such/file.csv" }));

        var error = await Assert.ThrowsAsync<FileNotFoundException>(() => provider.GetPlayersAsync());
        Assert.Contains("build_current_season.py", error.Message, StringComparison.Ordinal);
    }
}
