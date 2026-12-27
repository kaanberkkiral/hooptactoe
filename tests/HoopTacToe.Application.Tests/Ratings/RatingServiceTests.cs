using HoopTacToe.Application.Ratings;
using HoopTacToe.Domain.Enums;
using Microsoft.Extensions.Options;

namespace HoopTacToe.Application.Tests.Ratings;

[Trait("Category", "NFR-S4")]
public class RatingServiceTests
{
    private readonly RatingService service = new(Options.Create(new RatingOptions()));

    [Theory]
    [InlineData(800, false, MatchResult.Win, 820, false)]
    [InlineData(800, false, MatchResult.Draw, 805, false)]
    [InlineData(800, false, MatchResult.Loss, 800, false)] // below 1000 a loss costs nothing
    [InlineData(985, false, MatchResult.Win, 1005, true)] // reaching 1000 sets the floor
    [InlineData(995, false, MatchResult.Draw, 1000, true)] // exactly 1000 counts
    [InlineData(1000, true, MatchResult.Loss, 1000, true)] // at 1000: no loss
    [InlineData(1010, true, MatchResult.Loss, 1000, true)] // never below the floor
    [InlineData(1100, true, MatchResult.Loss, 1085, true)]
    [InlineData(1100, true, MatchResult.Win, 1120, true)]
    public void CalculateChange_FollowsTheFixedPointRules(int points, bool floor, MatchResult result, int expected, bool expectedFloor)
    {
        var change = service.CalculateChange(points, floor, result);

        Assert.Equal(new RatingChange(expected, expected - points, expectedFloor), change);
    }

    [Fact]
    public void FloorReached_NeverResets()
    {
        // A rating can only be below 1000 with FloorReached if the values changed; the flag still stays.
        Assert.True(service.CalculateChange(990, true, MatchResult.Loss).FloorReached);
    }

    [Fact]
    public void Values_ComeFromOptions()
    {
        var custom = new RatingService(Options.Create(new RatingOptions { StartPoints = 1000, WinPoints = 30, LossPoints = 10, Threshold = 1200 }));

        Assert.Equal(1000, custom.StartPoints);
        Assert.Equal(1030, custom.CalculateChange(1000, false, MatchResult.Win).Points);
        Assert.Equal(1000, custom.CalculateChange(1000, false, MatchResult.Loss).Points);
        Assert.Equal(1200, custom.CalculateChange(1205, true, MatchResult.Loss).Points);
    }
}
