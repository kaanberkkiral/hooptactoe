using HoopTacToe.Application.Demo;
using HoopTacToe.Domain.Enums;
using HoopTacToe.Domain.Rules;

namespace HoopTacToe.Application.Tests.Demo;

public class DemoScheduleTests
{
    private static DemoUser User(string name, int wins = 0, int draws = 0, int losses = 0) =>
        new() { UserName = name, Medium = new DemoRecord { Wins = wins, Draws = draws, Losses = losses } };

    [Fact]
    public void Plan_GivesEveryUserExactlyTheConfiguredResults()
    {
        DemoUser[] users = [User("a", wins: 5, draws: 1, losses: 1), User("b", wins: 1, draws: 2, losses: 3), User("c", draws: 1, losses: 2)];

        var plan = DemoSchedule.Plan(users, new Random(1));

        Assert.All(plan, m => Assert.Equal(DifficultyMode.Medium, m.Mode));
        Assert.All(plan, m => Assert.NotEqual(m.First, m.Second));
        for (var i = 0; i < users.Length; i++)
        {
            var played = plan.Where(m => m.First == i || m.Second == i).ToList();
            Assert.Equal(users[i].Medium.Wins, played.Count(m => m.Winner == i));
            Assert.Equal(users[i].Medium.Draws, played.Count(m => m.Winner is null));
            Assert.Equal(users[i].Medium.Losses, played.Count(m => m.Winner is { } w && w != i));
        }
    }

    [Fact]
    public void Plan_PairsTheUserWithTheMostOpenResultsFirst()
    {
        // Pairing the most wins with the most losses first would leave "a" with two wins and two own losses.
        DemoUser[] users = [User("a", wins: 12, losses: 2), User("b", wins: 8, losses: 1), User("c", wins: 5, losses: 2),
            User("d", wins: 2, losses: 5), User("e", wins: 1, losses: 8), User("f", losses: 10)];

        var plan = DemoSchedule.Plan(users, new Random(1));

        Assert.Equal(28, plan.Count);
        Assert.All(plan, m => Assert.NotEqual(m.First, m.Second));
    }

    [Fact]
    public void Plan_RejectsResultsThatOnlyOneUserCouldTake()
    {
        // Two of a's wins would need a's own losses.
        DemoUser[] users = [User("a", wins: 3, losses: 2), User("b", losses: 1)];

        Assert.Throws<InvalidOperationException>(() => DemoSchedule.Plan(users, new Random(1)));
    }

    [Fact]
    public void Plan_IsTheSameForTheSameSeed()
    {
        DemoUser[] users = [User("a", wins: 4, draws: 2), User("b", draws: 2, losses: 4)];

        Assert.Equal(DemoSchedule.Plan(users, new Random(7)), DemoSchedule.Plan(users, new Random(7)));
    }

    [Theory]
    [InlineData(Mark.X)]
    [InlineData(Mark.O)]
    public void Board_ForAWin_HasTheWinnersLineOnly(Mark winner)
    {
        for (var seed = 0; seed < 50; seed++)
        {
            var board = Cells(DemoSchedule.Board(winner, new Random(seed)));
            var loser = winner == Mark.X ? Mark.O : Mark.X;

            Assert.True(BoardLines.HasLine(board, winner));
            Assert.False(BoardLines.HasLine(board, loser));
            Assert.Equal(2, board.Count(c => c.ClaimedBy == loser));
        }
    }

    [Fact]
    public void Board_ForADraw_IsFullWithoutALine()
    {
        var board = Cells(DemoSchedule.Board(null, new Random(1)));

        Assert.All(board, c => Assert.Equal(CellState.Claimed, c.State));
        Assert.False(BoardLines.HasLine(board, Mark.X));
        Assert.False(BoardLines.HasLine(board, Mark.O));
    }

    [Fact]
    public void Options_RejectUnbalancedResults()
    {
        var options = new DemoSeedOptions { Users = [User("a", wins: 2), User("b", draws: 1, losses: 1)] };

        Assert.Equal(["DemoSeed: Medium wins must equal losses and draws must be even."], options.Validate());
    }

    private static List<BoardCell> Cells(IReadOnlyList<Mark?> marks) =>
        marks.Select(m => m is { } mark ? BoardCell.Claimed(mark) : BoardCell.Unopened).ToList();
}
