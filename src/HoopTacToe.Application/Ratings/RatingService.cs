using HoopTacToe.Domain.Enums;
using Microsoft.Extensions.Options;

namespace HoopTacToe.Application.Ratings;

/// <param name="Points">Rating after the match.</param>
/// <param name="Delta">Change applied (0 for a loss below the threshold).</param>
/// <param name="FloorReached">True once the rating has reached the threshold; never resets.</param>
public sealed record RatingChange(int Points, int Delta, bool FloorReached);

/// <summary>Rating rule of one finished match (fixed points; kept behind an interface so Elo could replace it).</summary>
public interface IRatingService
{
    int StartPoints { get; }

    RatingChange CalculateChange(int points, bool floorReached, MatchResult result);
}

/// <summary>
/// Win +20, draw +5, loss −15 only while the rating is above 1000; a rating that reached 1000 never drops below it
/// (PROJECT.md §4). Abandoned matches change nothing and never reach this service.
/// </summary>
internal sealed class RatingService(IOptions<RatingOptions> options) : IRatingService
{
    private readonly RatingOptions options = options.Value;

    public int StartPoints => options.StartPoints;

    public RatingChange CalculateChange(int points, bool floorReached, MatchResult result)
    {
        var newPoints = result switch
        {
            MatchResult.Win => points + options.WinPoints,
            MatchResult.Draw => points + options.DrawPoints,
            MatchResult.Loss when points > options.Threshold => Math.Max(points - options.LossPoints, options.Threshold),
            MatchResult.Loss => points,
            _ => throw new ArgumentOutOfRangeException(nameof(result), result, null),
        };

        return new RatingChange(newPoints, newPoints - points, floorReached || newPoints >= options.Threshold);
    }
}
