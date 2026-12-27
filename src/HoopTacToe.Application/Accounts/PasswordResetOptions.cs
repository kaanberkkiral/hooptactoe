namespace HoopTacToe.Application.Accounts;

/// <summary>Forgotten password settings (section <c>PasswordReset</c> in appsettings.json).</summary>
public sealed class PasswordResetOptions
{
    public const string SectionName = "PasswordReset";

    /// <summary>
    /// Address of the web client used in the e-mailed link. Configured instead of taken from the request, because a
    /// forged Host header could otherwise send the link, and with it the account, to another site.
    /// </summary>
    public string PublicUrl { get; set; } = "https://localhost:7154";

    /// <summary>Time to open the e-mailed link.</summary>
    public int LinkSeconds { get; set; } = 300;

    /// <summary>Time to save the new password after the link was opened.</summary>
    public int FormSeconds { get; set; } = 300;

    internal IEnumerable<string> Validate()
    {
        if (!Uri.TryCreate(PublicUrl, UriKind.Absolute, out var url) || url.Scheme != Uri.UriSchemeHttps)
        {
            yield return "PasswordReset:PublicUrl must be an absolute https address.";
        }

        if (LinkSeconds is < 1 or > 86_400 || FormSeconds is < 1 or > 86_400)
        {
            yield return "PasswordReset:LinkSeconds and FormSeconds must be between 1 and 86400.";
        }
    }
}
