namespace HoopTacToe.Application.Accounts;

/// <summary>Account and listing settings (section <c>Accounts</c> in appsettings.json).</summary>
public sealed class AccountOptions
{
    public const string SectionName = "Accounts";

    public int UserNameMinLength { get; set; } = 3;

    public int UserNameMaxLength { get; set; } = 20;

    /// <summary>Must match the Identity password rule (PROJECT.md §8).</summary>
    public int PasswordMinLength { get; set; } = 8;

    public int LeaderboardPageSize { get; set; } = 20;

    public int HistoryPageSize { get; set; } = 10;

    public int AdminUserPageSize { get; set; } = 20;

    /// <summary>
    /// Secret key of the banned e-mail hashes (user-secrets or environment outside Development). Changing it makes
    /// existing bans unrecognizable.
    /// </summary>
    public string? BannedEmailKey { get; set; }

    /// <summary>Hard mode suggestions: minimum typed characters and maximum suggestions.</summary>
    public int PlayerSearchMinLength { get; set; } = 2;

    public int PlayerSearchMaxResults { get; set; } = 8;

    /// <summary>Fuzzy score (0–100) a typo suggestion needs when prefix matches are too few.</summary>
    public int PlayerSearchFuzzyMinScore { get; set; } = 75;

    internal IEnumerable<string> Validate()
    {
        if (UserNameMinLength < 1 || UserNameMaxLength < UserNameMinLength || UserNameMaxLength > 64)
        {
            yield return "UserNameMinLength must be ≥ 1 and UserNameMaxLength between it and 64.";
        }

        if (PasswordMinLength < 8)
        {
            yield return "PasswordMinLength must be at least 8 (PROJECT.md §8).";
        }

        if (LeaderboardPageSize is < 1 or > 100 || HistoryPageSize is < 1 or > 100 || AdminUserPageSize is < 1 or > 100)
        {
            yield return "Page sizes must be between 1 and 100.";
        }

        if (BannedEmailKey is not { Length: >= 32 })
        {
            yield return "Accounts:BannedEmailKey must be a secret of at least 32 characters (user-secrets or environment variable).";
        }

        if (PlayerSearchMinLength < 1 || PlayerSearchMaxResults is < 1 or > 50 || PlayerSearchFuzzyMinScore is < 1 or > 100)
        {
            yield return "PlayerSearchMinLength must be ≥ 1, PlayerSearchMaxResults 1–50 and PlayerSearchFuzzyMinScore 1–100.";
        }
    }
}
