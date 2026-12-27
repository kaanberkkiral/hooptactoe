namespace HoopTacToe.Application.Abstractions;

/// <summary>Fuzzy similarity of two names (implemented with FuzzySharp in Infrastructure).</summary>
public interface INameMatcher
{
    /// <summary>
    /// Similarity 0–100 of two already normalized names (<see cref="Players.NameNormalizer"/>), comparing the whole
    /// names regardless of word order, so a surname alone does not score high against a full name.
    /// </summary>
    int Score(string normalizedQuery, string normalizedName);
}

public static class NameMatcherExtensions
{
    /// <summary>
    /// False when the lengths alone rule out <paramref name="minScore"/>: a Levenshtein ratio is at most
    /// 2·min(a, b) / (a + b), so most names are skipped before the expensive comparison (NFR-P3). Never changes a result.
    /// </summary>
    public static bool CanReach(string normalizedQuery, string normalizedName, int minScore)
    {
        int a = normalizedQuery.Length, b = normalizedName.Length;
        return a + b == 0 || 200.0 * Math.Min(a, b) / (a + b) >= minScore;
    }

    /// <summary>The score, or 0 without comparing when the lengths cannot reach <paramref name="minScore"/>.</summary>
    public static int ScoreAtLeast(this INameMatcher matcher, string normalizedQuery, string normalizedName, int minScore) =>
        CanReach(normalizedQuery, normalizedName, minScore) ? matcher.Score(normalizedQuery, normalizedName) : 0;
}
