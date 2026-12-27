using HoopTacToe.Domain.Enums;

namespace HoopTacToe.Application.Game;

/// <summary>A multiple-choice option of a cell; <paramref name="Key"/> is 'A'–'E'.</summary>
public sealed record GridOption(char Key, int PlayerId, bool IsCorrect);

/// <summary>
/// One generated cell. Easy/Medium: <paramref name="TargetPlayerId"/> is the one correct option.
/// Hard: no target and no options — any player who played for both franchises is correct.
/// </summary>
public sealed record GridCell(int Row, int Col, int RowTeamId, int ColumnTeamId, int? TargetPlayerId, IReadOnlyList<GridOption> Options);

/// <summary>A generated board: 3 row and 3 column franchises (6 distinct) and the 9 cells row by row.</summary>
public sealed record GeneratedGrid(
    DifficultyMode Mode,
    IReadOnlyList<int> RowTeamIds,
    IReadOnlyList<int> ColumnTeamIds,
    IReadOnlyList<GridCell> Cells)
{
    public GridCell this[int row, int col] => Cells[row * RowTeamIds.Count + col];
}
