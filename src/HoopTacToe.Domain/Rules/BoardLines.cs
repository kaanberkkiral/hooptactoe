using HoopTacToe.Domain.Enums;

namespace HoopTacToe.Domain.Rules;

/// <summary>State of one cell as the board rules see it. <paramref name="ClaimedBy"/> is set only for claimed cells.</summary>
public readonly record struct BoardCell(CellState State, Mark? ClaimedBy = null)
{
    public static BoardCell Unopened { get; } = new(CellState.Unopened);

    public static BoardCell Neutral { get; } = new(CellState.Neutral);

    public static BoardCell Claimed(Mark mark) => new(CellState.Claimed, mark);

    /// <summary>Unopened or open cells can still be claimed by either player.</summary>
    public bool IsUnresolved => State is CellState.Unopened or CellState.Open;
}

/// <summary>
/// Tic-Tac-Toe rules of the 3×3 board (PROJECT.md §3). Cells are indexed row by row: index = row * 3 + col.
/// </summary>
public static class BoardLines
{
    public const int Size = 3;
    public const int CellCount = Size * Size;

    /// <summary>The 8 lines: 3 rows, 3 columns, 2 diagonals.</summary>
    public static IReadOnlyList<IReadOnlyList<int>> All { get; } =
    [
        [0, 1, 2], [3, 4, 5], [6, 7, 8],
        [0, 3, 6], [1, 4, 7], [2, 5, 8],
        [0, 4, 8], [2, 4, 6],
    ];

    public static int IndexOf(int row, int col)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(row);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(row, Size);
        ArgumentOutOfRangeException.ThrowIfNegative(col);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(col, Size);
        return row * Size + col;
    }

    /// <summary>True if <paramref name="mark"/> owns all three cells of any line.</summary>
    public static bool HasLine(IReadOnlyList<BoardCell> cells, Mark mark)
    {
        EnsureBoard(cells);
        return All.Any(line => line.All(i => cells[i].ClaimedBy == mark));
    }

    /// <summary>
    /// True if <paramref name="mark"/> can still complete a line: some line has no cell owned by the opponent
    /// and no neutral cell (neutral cells block both players).
    /// </summary>
    public static bool CanStillWin(IReadOnlyList<BoardCell> cells, Mark mark)
    {
        EnsureBoard(cells);
        return All.Any(line => line.All(i => cells[i].IsUnresolved || cells[i].ClaimedBy == mark));
    }

    /// <summary>Early draw: neither player can still complete any line (a full board without a line included).</summary>
    public static bool IsEarlyDraw(IReadOnlyList<BoardCell> cells) =>
        !CanStillWin(cells, Mark.X) && !CanStillWin(cells, Mark.O);

    private static void EnsureBoard(IReadOnlyList<BoardCell> cells)
    {
        ArgumentNullException.ThrowIfNull(cells);
        if (cells.Count != CellCount)
        {
            throw new ArgumentException($"A board has {CellCount} cells, got {cells.Count}.", nameof(cells));
        }
    }
}
