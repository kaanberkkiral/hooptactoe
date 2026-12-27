using HoopTacToe.Application.Players;
using HoopTacToe.Domain.Enums;
using HoopTacToe.Domain.Rules;
using Microsoft.Extensions.Options;

namespace HoopTacToe.Application.Game;

public interface IGridGenerator
{
    /// <summary>Generates a board from the current player index; every cell has enough valid answers for the mode.</summary>
    GeneratedGrid Generate(DifficultyMode mode);
}

/// <summary>
/// Picks 6 distinct franchises at random until all 9 row × column pairs have at least
/// <see cref="GameOptions.MinCandidatesPerCell"/> candidates (Easy: well-known players with a photo), then picks a
/// target and options per cell. The same player may be the target of several cells (PROJECT.md §2).
/// </summary>
internal sealed class GridGenerator(
    IPlayerIndexProvider indexProvider,
    IOptionBuilder optionBuilder,
    IOptions<GameOptions> options,
    Random? random = null) : IGridGenerator
{
    private const int MaxAttempts = 500;

    private readonly Random random = random ?? Random.Shared;

    public GeneratedGrid Generate(DifficultyMode mode)
    {
        var index = indexProvider.Current;
        if (!index.IsLoaded)
        {
            throw new InvalidOperationException("Player data is not loaded; import the dataset first.");
        }

        var settings = options.Value;
        var teamIds = index.Teams.Select(t => t.Id).ToArray();
        if (teamIds.Length < 2 * BoardLines.Size)
        {
            throw new InvalidOperationException($"A grid needs {2 * BoardLines.Size} franchises, the index has {teamIds.Length}.");
        }

        for (var attempt = 0; attempt < MaxAttempts; attempt++)
        {
            random.Shuffle(teamIds);
            var rows = teamIds[..BoardLines.Size];
            var columns = teamIds[BoardLines.Size..(2 * BoardLines.Size)];

            var pairs = new FranchisePair[BoardLines.CellCount];
            var solvable = true;
            for (var cell = 0; cell < BoardLines.CellCount && solvable; cell++)
            {
                var pair = index.GetPair(rows[cell / BoardLines.Size], columns[cell % BoardLines.Size]);
                solvable = pair is not null && Candidates(index, pair, mode).Count >= settings.MinCandidatesPerCell;
                pairs[cell] = pair!;
            }

            if (solvable)
            {
                return Build(index, mode, settings.For(mode).OptionCount, rows, columns, pairs);
            }
        }

        throw new InvalidOperationException(
            $"No {mode} grid with {settings.MinCandidatesPerCell} candidates per cell found in {MaxAttempts} attempts.");
    }

    /// <summary>Players that can be a cell's answer in this mode.</summary>
    internal static IReadOnlyList<int> Candidates(PlayerIndex index, FranchisePair pair, DifficultyMode mode) =>
        mode == DifficultyMode.Easy
            ? pair.PlayerIds.Where(id => index.GetPlayer(id) is { IsWellKnown: true, HasPhoto: true }).ToArray()
            : pair.PlayerIds;

    private GeneratedGrid Build(PlayerIndex index, DifficultyMode mode, int optionCount, int[] rows, int[] columns, FranchisePair[] pairs)
    {
        var cells = new GridCell[BoardLines.CellCount];
        for (var cell = 0; cell < cells.Length; cell++)
        {
            int row = cell / BoardLines.Size, col = cell % BoardLines.Size;
            if (mode == DifficultyMode.Hard)
            {
                cells[cell] = new GridCell(row, col, rows[row], columns[col], null, []);
                continue;
            }

            var candidates = Candidates(index, pairs[cell], mode);
            var target = candidates[random.Next(candidates.Count)];
            var cellOptions = optionBuilder.Build(index, mode, rows[row], columns[col], target, optionCount);
            cells[cell] = new GridCell(row, col, rows[row], columns[col], target, cellOptions);
        }

        return new GeneratedGrid(mode, rows, columns, cells);
    }
}
