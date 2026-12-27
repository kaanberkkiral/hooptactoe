using HoopTacToe.Application.Game;
using HoopTacToe.Domain.Enums;

namespace HoopTacToe.Application.Tests.Game;

public class OptionBuilderTests
{
    private const int Row = 1, Col = 2, Other = 3;

    [Fact]
    public void Distractors_AreInvalidPlausibleAndDistinct()
    {
        var index = TestIndex.Full().Build();
        var target = index.GetPair(Row, Col)!.PlayerIds[0];

        for (var seed = 0; seed < 50; seed++)
        {
            var options = new OptionBuilder(new Random(seed)).Build(index, DifficultyMode.Medium, Row, Col, target, 5);

            Assert.Equal("ABCDE", string.Concat(options.Select(o => o.Key)));
            Assert.Equal(target, Assert.Single(options, o => o.IsCorrect).PlayerId);
            Assert.Equal(5, options.Select(o => index.GetPlayer(o.PlayerId)!.NormalizedName).Distinct().Count());
            Assert.All(options.Where(o => !o.IsCorrect), o =>
            {
                Assert.False(index.PlayedForBoth(o.PlayerId, Row, Col));
                var teams = index.GetPlayer(o.PlayerId)!.TeamIds;
                Assert.True(teams.Contains(Row) || teams.Contains(Col)); // played for exactly one of the two
            });
        }
    }

    [Fact]
    public void Easy_UsesOnlyWellKnownDistractors()
    {
        var index = TestIndex.Full().Build();
        var target = index.GetPair(Row, Col)!.PlayerIds[0];

        for (var seed = 0; seed < 50; seed++)
        {
            var options = new OptionBuilder(new Random(seed)).Build(index, DifficultyMode.Easy, Row, Col, target, 4);

            Assert.All(options, o => Assert.True(index.GetPlayer(o.PlayerId)!.IsWellKnown));
        }
    }

    [Fact]
    public void NamesakeOfAValidPlayer_IsNeverADistractor()
    {
        var index = new TestIndex().WithTeams(3)
            .Player(1, "John Smith", true, true, Row, Col)
            .Player(2, "John Smith", true, true, Row) // invalid, but would look like the correct answer
            .Player(3, "Ann Row", true, false, Row)
            .Player(4, "Bob Col", true, false, Col)
            .Player(5, "Cy Row", true, false, Row)
            .Player(6, "Dee Col", true, false, Col)
            .Build();

        for (var seed = 0; seed < 30; seed++)
        {
            var options = new OptionBuilder(new Random(seed)).Build(index, DifficultyMode.Medium, Row, Col, 1, 5);

            Assert.DoesNotContain(options, o => o.PlayerId == 2);
        }
    }

    [Fact]
    public void TooFewPlausibleDistractors_AreFilledWithOtherInvalidPlayers()
    {
        var index = new TestIndex().WithTeams(3)
            .Player(1, "Target Player", true, true, Row, Col)
            .Player(2, "Only Row", true, false, Row)
            .Player(3, "Elsewhere One", true, false, Other)
            .Player(4, "Elsewhere Two", true, false, Other)
            .Player(5, "Elsewhere Three", true, false, Other)
            .Build();

        var options = new OptionBuilder(new Random(1)).Build(index, DifficultyMode.Medium, Row, Col, 1, 4);

        Assert.Equal(4, options.Count);
        Assert.Contains(options, o => o.PlayerId == 2); // the plausible one always comes first
    }

    [Fact]
    public void NotEnoughDistractors_Throws()
    {
        var index = new TestIndex().WithTeams(2)
            .Player(1, "Target Player", true, true, Row, Col)
            .Player(2, "Only Row", true, false, Row)
            .Build();

        Assert.Throws<InvalidOperationException>(() => new OptionBuilder(new Random(1)).Build(index, DifficultyMode.Medium, Row, Col, 1, 4));
    }

    [Fact]
    public void InvalidTarget_Throws()
    {
        var index = TestIndex.Full().Build();
        var notBoth = index.Players.First(p => p.TeamIds.Count == 1 && p.TeamIds.Contains(Row)).Id;

        Assert.Throws<ArgumentException>(() => new OptionBuilder().Build(index, DifficultyMode.Medium, Row, Col, notBoth, 5));
    }
}
