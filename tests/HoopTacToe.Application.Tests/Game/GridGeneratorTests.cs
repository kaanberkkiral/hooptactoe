using HoopTacToe.Application.Game;
using HoopTacToe.Application.Players;
using HoopTacToe.Domain.Enums;
using Microsoft.Extensions.Options;

namespace HoopTacToe.Application.Tests.Game;

[Trait("Category", "NFR-S4")]
public class GridGeneratorTests
{
    [Fact]
    public void Easy_HasSixFranchisesAndAWellKnownTargetWithPhotoPerCell()
    {
        var index = TestIndex.Full().Build();
        var grid = Generator(index, seed: 1).Generate(DifficultyMode.Easy);

        Assert.Equal(6, grid.RowTeamIds.Concat(grid.ColumnTeamIds).Distinct().Count());
        Assert.Equal(9, grid.Cells.Count);
        Assert.All(grid.Cells, cell =>
        {
            Assert.Equal(grid.RowTeamIds[cell.Row], cell.RowTeamId);
            Assert.Equal(grid.ColumnTeamIds[cell.Col], cell.ColumnTeamId);

            var target = index.GetPlayer(cell.TargetPlayerId!.Value)!;
            Assert.True(target is { IsWellKnown: true, HasPhoto: true });
            Assert.True(index.PlayedForBoth(target.Id, cell.RowTeamId, cell.ColumnTeamId));

            Assert.Equal("ABCD", string.Concat(cell.Options.Select(o => o.Key)));
            Assert.Equal(target.Id, Assert.Single(cell.Options, o => o.IsCorrect).PlayerId);
        });
    }

    [Fact]
    public void Medium_HasFiveOptions_AndHardHasNoTargetOrOptions()
    {
        var generator = Generator(TestIndex.Full().Build(), seed: 2);

        Assert.All(generator.Generate(DifficultyMode.Medium).Cells, c => Assert.Equal(5, c.Options.Count));
        Assert.All(generator.Generate(DifficultyMode.Hard).Cells, c =>
        {
            Assert.Null(c.TargetPlayerId);
            Assert.Empty(c.Options);
        });
    }

    [Fact]
    public void SameSeed_GivesTheSameGrid()
    {
        var index = TestIndex.Full().Build();

        var first = Generator(index, seed: 42).Generate(DifficultyMode.Medium);
        var second = Generator(index, seed: 42).Generate(DifficultyMode.Medium);

        Assert.Equal(first.RowTeamIds, second.RowTeamIds);
        Assert.Equal(first.ColumnTeamIds, second.ColumnTeamIds);
        Assert.Equal(first.Cells.Select(c => c.Options.Select(o => o.PlayerId)), second.Cells.Select(c => c.Options.Select(o => o.PlayerId)));
    }

    [Fact]
    public void PairsWithTooFewCandidates_AreNeverOpposite()
    {
        // Teams 1 and 2 share only two players: they may both be rows (or both columns) but never meet in a cell.
        var generator = Generator(TestIndex.Full(firstPairCount: 2).Build(), seed: 7);
        for (var i = 0; i < 200; i++)
        {
            var grid = generator.Generate(DifficultyMode.Hard);
            Assert.DoesNotContain(grid.Cells, c => (c.RowTeamId, c.ColumnTeamId) is (1, 2) or (2, 1));
        }
    }

    [Fact]
    public void EasyCounts_OnlyWellKnownPlayersWithPhoto()
    {
        // Every pair has three players, but in Easy one of them lacks a photo → no Easy grid, Medium is fine.
        var index = new TestIndex().WithTeams(6);
        var id = 1;
        for (var a = 1; a <= 6; a++)
        {
            for (var b = a + 1; b <= 6; b++)
            {
                index.Player(id++, $"A {a} {b}", true, true, a, b);
                index.Player(id++, $"B {a} {b}", true, true, a, b);
                index.Player(id++, $"C {a} {b}", true, false, a, b);
            }
        }

        var generator = Generator(index.Build(), seed: 3);

        Assert.Throws<InvalidOperationException>(() => generator.Generate(DifficultyMode.Easy));
        Assert.Equal(9, generator.Generate(DifficultyMode.Hard).Cells.Count);
    }

    [Fact]
    public void NotLoadedIndex_Throws()
    {
        var generator = Generator(PlayerIndex.Empty, seed: 1);

        Assert.Throws<InvalidOperationException>(() => generator.Generate(DifficultyMode.Easy));
    }

    [Fact]
    public void MinCandidates_ComesFromOptions()
    {
        var generator = Generator(TestIndex.Full(perPair: 3).Build(), seed: 1, new GameOptions { MinCandidatesPerCell = 4 });

        Assert.Throws<InvalidOperationException>(() => generator.Generate(DifficultyMode.Easy));
    }

    private static GridGenerator Generator(PlayerIndex index, int seed, GameOptions? options = null) =>
        new(TestIndex.ProviderFor(index), new OptionBuilder(new Random(seed)), Options.Create(options ?? new GameOptions()), new Random(seed));
}
