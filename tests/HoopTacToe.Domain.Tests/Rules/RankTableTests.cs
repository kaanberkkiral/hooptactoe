using HoopTacToe.Domain.Rules;

namespace HoopTacToe.Domain.Tests.Rules;

[Trait("Category", "NFR-S4")]
public class RankTableTests
{
    [Theory]
    [InlineData(700, "Rookie 1★")]
    [InlineData(800, "Rookie 1★")]
    [InlineData(849, "Rookie 1★")]
    [InlineData(850, "Rookie 2★")]
    [InlineData(999, "Rookie 4★")]
    [InlineData(1000, "Starter 1★")]
    [InlineData(1049, "Starter 1★")]
    [InlineData(1249, "Starter 5★")]
    [InlineData(1250, "All-Star 1★")]
    [InlineData(1500, "All-NBA 1★")]
    [InlineData(1750, "MVP 1★")]
    [InlineData(2000, "Hall of Fame 1★")]
    [InlineData(2249, "Hall of Fame 5★")]
    [InlineData(2250, "GOAT")]
    [InlineData(5000, "GOAT")]
    public void GetRank_UsesFiftyPointsPerStar(int points, string expected)
    {
        Assert.Equal(expected, RankTable.GetRank(points).ToString());
    }

    [Fact]
    public void Goat_HasNoStars()
    {
        Assert.Equal(new Rank(RankTier.Goat, 0), RankTable.GetRank(2300));
    }
}
