namespace HoopTacToe.Domain.Rules;

/// <summary>Rank tiers from lowest to highest (PROJECT.md §4).</summary>
public enum RankTier : byte
{
    Rookie = 1,
    Starter = 2,
    AllStar = 3,
    AllNba = 4,
    Mvp = 5,
    HallOfFame = 6,
    Goat = 7,
}

/// <summary>A rank: tier plus 1–5 stars (Rookie 1–4, GOAT has none).</summary>
public sealed record Rank(RankTier Tier, int Stars)
{
    public string Name => Tier switch
    {
        RankTier.Rookie => "Rookie",
        RankTier.Starter => "Starter",
        RankTier.AllStar => "All-Star",
        RankTier.AllNba => "All-NBA",
        RankTier.Mvp => "MVP",
        RankTier.HallOfFame => "Hall of Fame",
        RankTier.Goat => "GOAT",
        _ => throw new ArgumentOutOfRangeException(nameof(Tier), Tier, null),
    };

    public override string ToString() => Stars == 0 ? Name : $"{Name} {Stars}★";
}

/// <summary>
/// Rating points → rank, 50 points per star. Rookie 800–999 (4 stars); Starter, All-Star, All-NBA, MVP and
/// Hall of Fame 250 points each from 1000 (5 stars); GOAT from 2250.
/// </summary>
public static class RankTable
{
    public const int PointsPerStar = 50;
    public const int RookieFrom = 800;
    public const int StarterFrom = 1000;
    public const int GoatFrom = 2250;

    private const int TierWidth = 5 * PointsPerStar;

    private static readonly RankTier[] StarTiers =
        [RankTier.Starter, RankTier.AllStar, RankTier.AllNba, RankTier.Mvp, RankTier.HallOfFame];

    /// <summary>Ratings never drop below the start value, but anything under 800 is shown as Rookie 1★.</summary>
    public static Rank GetRank(int points)
    {
        if (points >= GoatFrom)
        {
            return new Rank(RankTier.Goat, 0);
        }

        if (points < StarterFrom)
        {
            return new Rank(RankTier.Rookie, Math.Max(points - RookieFrom, 0) / PointsPerStar + 1);
        }

        var above = points - StarterFrom;
        return new Rank(StarTiers[above / TierWidth], above % TierWidth / PointsPerStar + 1);
    }
}
