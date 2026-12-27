namespace HoopTacToe.Application.Ratings;

/// <summary>Rating points (section <c>Rating</c> in appsettings.json, PROJECT.md §4).</summary>
public sealed class RatingOptions
{
    public const string SectionName = "Rating";

    public int StartPoints { get; set; } = 800;

    public int WinPoints { get; set; } = 20;

    public int DrawPoints { get; set; } = 5;

    /// <summary>Points lost by a loss, only above <see cref="Threshold"/>.</summary>
    public int LossPoints { get; set; } = 15;

    /// <summary>Losses cost points only above this rating; once reached, the rating never drops below it.</summary>
    public int Threshold { get; set; } = 1000;

    internal IEnumerable<string> Validate()
    {
        if (StartPoints < 0 || WinPoints < 0 || DrawPoints < 0 || LossPoints < 0)
        {
            yield return "Rating points must not be negative.";
        }

        if (Threshold < StartPoints)
        {
            yield return "Threshold must not be below StartPoints.";
        }
    }
}
