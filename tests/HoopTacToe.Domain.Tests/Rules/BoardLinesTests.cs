using HoopTacToe.Domain.Enums;
using HoopTacToe.Domain.Rules;

namespace HoopTacToe.Domain.Tests.Rules;

[Trait("Category", "NFR-S4")]
public class BoardLinesTests
{
    [Fact]
    public void All_HasThreeRowsThreeColumnsAndTwoDiagonals()
    {
        // Cells are numbered row by row:  0 1 2 / 3 4 5 / 6 7 8
        int[][] expected =
        [
            [0, 1, 2], [3, 4, 5], [6, 7, 8], // rows
            [0, 3, 6], [1, 4, 7], [2, 5, 8], // columns
            [0, 4, 8], [2, 4, 6],            // diagonals
        ];

        Assert.Equal(expected, BoardLines.All.Select(line => line.ToArray()).ToArray());
    }

    [Fact]
    public void IndexOf_NumbersCellsRowByRow()
    {
        for (var row = 0; row < BoardLines.Size; row++)
        {
            for (var col = 0; col < BoardLines.Size; col++)
            {
                Assert.Equal(row * 3 + col, BoardLines.IndexOf(row, col));
            }
        }
    }

    [Theory]
    [InlineData("XXX......")] // top row
    [InlineData("...XXX...")] // middle row
    [InlineData("......XXX")] // bottom row
    [InlineData("X..X..X..")] // left column
    [InlineData(".X..X..X.")] // middle column
    [InlineData("..X..X..X")] // right column
    [InlineData("X...X...X")] // diagonal
    [InlineData("..X.X.X..")] // anti-diagonal
    public void HasLine_FindsEveryLineForBothPlayers(string board)
    {
        var cells = Parse(board);
        Assert.True(BoardLines.HasLine(cells, Mark.X));
        Assert.False(BoardLines.HasLine(cells, Mark.O));

        // The same line owned by O.
        var swapped = Parse(board.Replace('X', 'O'));
        Assert.True(BoardLines.HasLine(swapped, Mark.O));
        Assert.False(BoardLines.HasLine(swapped, Mark.X));
    }

    [Fact]
    public void HasLine_IgnoresNeutralAndOpponentCells()
    {
        Assert.False(BoardLines.HasLine(Parse("XXN......"), Mark.X));
        Assert.False(BoardLines.HasLine(Parse("XXO......"), Mark.X));
    }

    [Fact]
    public void CanStillWin_WhileOneLineHasOnlyOwnOrOpenCells()
    {
        // X: rows/cols/diagonals all blocked except the right column (2, 5, 8 are X/open).
        var cells = Parse("ONX" +
                          "XO." +
                          "NX.");

        Assert.True(BoardLines.CanStillWin(cells, Mark.X));
        Assert.True(BoardLines.CanStillWin(cells, Mark.O)); // diagonal 0-4-8
        Assert.False(BoardLines.IsEarlyDraw(cells));
    }

    [Fact]
    public void NeutralCells_BlockBothPlayers()
    {
        var cells = Parse("XNO" +
                          "NNN" +
                          "ONX");

        Assert.False(BoardLines.CanStillWin(cells, Mark.X));
        Assert.False(BoardLines.CanStillWin(cells, Mark.O));
        Assert.True(BoardLines.IsEarlyDraw(cells));
    }

    [Fact]
    public void IsEarlyDraw_BeforeTheBoardIsFull()
    {
        // Two cells (5 and 7) still unopened, but every line holds both marks or a neutral cell.
        var cells = Parse("XOX" +
                          "OX." +
                          "O.N");

        Assert.False(BoardLines.HasLine(cells, Mark.X));
        Assert.True(BoardLines.IsEarlyDraw(cells));
    }

    [Fact]
    public void FullBoardWithoutALine_IsADraw()
    {
        var cells = Parse("XOX" +
                          "XOO" +
                          "OXX");

        Assert.False(BoardLines.HasLine(cells, Mark.X));
        Assert.False(BoardLines.HasLine(cells, Mark.O));
        Assert.True(BoardLines.IsEarlyDraw(cells));
    }

    [Fact]
    public void EmptyBoard_IsNotADraw()
    {
        Assert.False(BoardLines.IsEarlyDraw(Parse(".........")));
    }

    [Fact]
    public void OpenCells_CountAsUnresolved()
    {
        var cells = Parse("XX.......").ToArray();
        cells[2] = new BoardCell(CellState.Open);

        Assert.True(BoardLines.CanStillWin(cells, Mark.X));
    }

    [Fact]
    public void WrongBoardSize_Throws()
    {
        Assert.Throws<ArgumentException>(() => BoardLines.HasLine(Parse("XXX"), Mark.X));
    }

    /// <summary>'.' unopened, 'N' neutral, 'X'/'O' claimed.</summary>
    private static BoardCell[] Parse(string board) => board.Select(c => c switch
    {
        'X' => BoardCell.Claimed(Mark.X),
        'O' => BoardCell.Claimed(Mark.O),
        'N' => BoardCell.Neutral,
        _ => BoardCell.Unopened,
    }).ToArray();
}
