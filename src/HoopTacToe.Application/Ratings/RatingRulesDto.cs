namespace HoopTacToe.Application.Ratings;

/// <summary>
/// The rating points of a match result, as configured (<see cref="RatingOptions"/>), for the Play screen.
/// A loss costs <paramref name="LossPoints"/> only above <paramref name="Threshold"/>.
/// </summary>
public sealed record RatingRulesDto(int WinPoints, int DrawPoints, int LossPoints, int Threshold)
{
    public static RatingRulesDto From(RatingOptions options) =>
        new(options.WinPoints, options.DrawPoints, options.LossPoints, options.Threshold);
}
