using HoopTacToe.Application.Game;
using HoopTacToe.Application.Players;
using HoopTacToe.Domain.Entities;
using HoopTacToe.Domain.Enums;
using HoopTacToe.Infrastructure.Import;
using HoopTacToe.Infrastructure.Matching;
using HoopTacToe.Integration.Tests.Import;
using Microsoft.Extensions.Options;

namespace HoopTacToe.Integration.Tests.Game;

/// <summary>Game rules on the real dataset with the FuzzySharp matcher (skipped when data/raw is missing).</summary>
public class RealGameDataTests
{
    private static readonly Lazy<PlayerIndex> Index = new(BuildIndex);

    /// <summary>The real dataset as an index, built once per test run (shared with the performance tests).</summary>
    internal static PlayerIndex RealIndex => Index.Value;

    [RequiresDatasetFact]
    public void Generator_BuildsValidGridsInEveryMode()
    {
        var index = Index.Value;
        var options = new GameOptions();

        foreach (var mode in Enum.GetValues<DifficultyMode>())
        {
            for (var seed = 0; seed < 100; seed++)
            {
                var grid = Generator(seed).Generate(mode);

                Assert.Equal(6, grid.RowTeamIds.Concat(grid.ColumnTeamIds).Distinct().Count());
                Assert.All(grid.Cells, cell =>
                {
                    var pair = index.GetPair(cell.RowTeamId, cell.ColumnTeamId)!;
                    Assert.True(GridGenerator.Candidates(index, pair, mode).Count >= options.MinCandidatesPerCell);
                    if (mode == DifficultyMode.Hard)
                    {
                        return;
                    }

                    Assert.Equal(options.For(mode).OptionCount, cell.Options.Count);
                    Assert.All(cell.Options, o => Assert.Equal(o.IsCorrect, index.PlayedForBoth(o.PlayerId, cell.RowTeamId, cell.ColumnTeamId)));
                    if (mode == DifficultyMode.Easy)
                    {
                        Assert.True(index.GetPlayer(cell.TargetPlayerId!.Value)!.HasPhoto);
                        Assert.All(cell.Options, o => Assert.True(index.GetPlayer(o.PlayerId)!.IsWellKnown));
                    }
                });
            }
        }
    }

    [RequiresDatasetFact]
    public void WeakestEasyPair_CanStillBeChosen()
    {
        var index = Index.Value;
        var codes = index.Teams.ToDictionary(t => t.Code, t => t.Id);

        var pair = index.GetPair(codes["NOP"], codes["UTA"])!;

        Assert.Equal(3, GridGenerator.Candidates(index, pair, DifficultyMode.Easy).Count);
    }

    [RequiresDatasetTheory]
    [InlineData("LeBron James", "CLE", "MIA", AttemptOutcome.Correct)]
    [InlineData("lebron jmaes", "CLE", "MIA", AttemptOutcome.Correct)] // typo
    [InlineData("James LeBron", "CLE", "MIA", AttemptOutcome.Correct)] // word order
    [InlineData("Nikola Jokic", "DEN", "MIA", AttemptOutcome.Wrong)]
    [InlineData("Micheal Jordan", "CHI", "WAS", AttemptOutcome.Correct)]
    [InlineData("Jordan", "CHI", "WAS", AttemptOutcome.Ambiguous)] // surname only
    [InlineData("Shaquille ONeal", "LAL", "ORL", AttemptOutcome.Correct)]
    [InlineData("Zzzz Qqqq", "LAL", "ORL", AttemptOutcome.Wrong)]
    public void HardAnswers_WithFuzzySharp(string text, string row, string column, AttemptOutcome expected)
    {
        var index = Index.Value;
        var codes = index.Teams.ToDictionary(t => t.Code, t => t.Id);
        var cell = new GridCell(0, 0, codes[row], codes[column], null, []);
        var validator = new AnswerValidator(new FuzzyNameMatcher(), Options.Create(new GameOptions()));

        Assert.Equal(expected, validator.ValidateText(index, cell, text).Outcome);
    }

    private static GridGenerator Generator(int seed) =>
        new(TestPlayerIndexProvider.For(Index.Value), new OptionBuilder(new Random(seed)), Options.Create(new GameOptions()), new Random(seed));

    /// <summary>The real dataset as the database would hold it: ids assigned in file order.</summary>
    private static PlayerIndex BuildIndex()
    {
        var dataset = DatasetReader.Read(TestPaths.RawDataset, RealDatasetTests.RealOptions());
        var teamIds = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var team in dataset.Teams)
        {
            team.Id = teamIds[team.Code] = teamIds.Count + 1;
        }

        var players = new Dictionary<string, Player>(StringComparer.Ordinal);
        foreach (var player in dataset.Players)
        {
            player.Id = players.Count + 1;
            players[player.BbrefId] = player;
        }

        foreach (var stint in dataset.Stints)
        {
            var player = players[stint.BbrefId];
            player.PlayerTeams.Add(new PlayerTeam { PlayerId = player.Id, TeamId = teamIds[stint.TeamCode] });
        }

        return PlayerIndex.Build(dataset.Teams, dataset.Players);
    }

    private sealed class TestPlayerIndexProvider(PlayerIndex index) : IPlayerIndexProvider
    {
        public PlayerIndex Current => index;

        public static IPlayerIndexProvider For(PlayerIndex index) => new TestPlayerIndexProvider(index);

        public Task<PlayerIndex> ReloadAsync(CancellationToken cancellationToken = default) => Task.FromResult(index);
    }
}
