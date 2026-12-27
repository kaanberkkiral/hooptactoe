namespace HoopTacToe.Web.Security;

/// <summary>Request limits (section <c>RateLimiting</c> in appsettings.json, PROJECT.md §8).</summary>
public sealed class RateLimitingOptions
{
    public const string SectionName = "RateLimiting";

    public const string LoginPolicy = "login";
    public const string SearchPolicy = "search";
    public const string PasswordResetPolicy = "password-reset";

    /// <summary>Login attempts per client IP address and window (Identity lockout protects each account on top).</summary>
    public int LoginPermitLimit { get; set; } = 10;

    public int LoginWindowSeconds { get; set; } = 60;

    /// <summary>Password reset e-mails per client IP address and window, so nobody's mailbox can be flooded.</summary>
    public int PasswordResetPermitLimit { get; set; } = 5;

    public int PasswordResetWindowSeconds { get; set; } = 300;

    /// <summary>Player search calls per user and window (one call per keystroke at most).</summary>
    public int SearchPermitLimit { get; set; } = 30;

    public int SearchWindowSeconds { get; set; } = 10;

    /// <summary>MatchHub calls per connection and window.</summary>
    public int HubPermitLimit { get; set; } = 20;

    public int HubWindowSeconds { get; set; } = 5;
}
