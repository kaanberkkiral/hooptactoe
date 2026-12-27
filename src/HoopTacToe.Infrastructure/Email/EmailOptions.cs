namespace HoopTacToe.Infrastructure.Email;

/// <summary>
/// Mail server (section <c>Email</c>). User name and password belong in user-secrets or environment variables. Without
/// them e-mails are written to <see cref="PickupFolder"/> if it is set (Development), otherwise they are not delivered.
/// </summary>
public sealed class EmailOptions
{
    public const string SectionName = "Email";

    public string Host { get; set; } = "smtp.gmail.com";

    /// <summary>Port with STARTTLS.</summary>
    public int Port { get; set; } = 587;

    public string? UserName { get; set; }

    public string? Password { get; set; }

    /// <summary>Sender address; the user name if empty.</summary>
    public string? FromAddress { get; set; }

    public string FromName { get; set; } = "HoopTacToe";

    public int TimeoutSeconds { get; set; } = 20;

    public string? PickupFolder { get; set; }

    public bool HasMailServer => !string.IsNullOrWhiteSpace(UserName) && !string.IsNullOrWhiteSpace(Password);
}
