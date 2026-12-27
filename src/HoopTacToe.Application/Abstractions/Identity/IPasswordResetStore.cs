namespace HoopTacToe.Application.Abstractions.Identity;

/// <summary>The two steps of a password reset; a token of one step is not valid for the other.</summary>
public enum PasswordResetStep
{
    /// <summary>Token in the e-mailed link: opens the form.</summary>
    Link,

    /// <summary>Token of the opened form: sets the new password.</summary>
    Form,
}

public enum PasswordResetStatus
{
    Changed,
    InvalidToken,
    RejectedPassword,
}

/// <summary>
/// Password reset tokens (implemented with Identity in Persistence). Tokens expire and are bound to the user's security
/// stamp, so changing the password makes every older token useless.
/// </summary>
public interface IPasswordResetStore
{
    Task<string> CreateTokenAsync(int userId, PasswordResetStep step, CancellationToken cancellationToken = default);

    /// <summary>False for an expired, used, foreign or malformed token and for an inactive account.</summary>
    Task<bool> IsValidAsync(int userId, PasswordResetStep step, string token, CancellationToken cancellationToken = default);

    /// <summary>Sets the password with a <see cref="PasswordResetStep.Form"/> token, lifts a lockout and ends all sessions.</summary>
    Task<PasswordResetStatus> ResetAsync(int userId, string token, string newPassword, CancellationToken cancellationToken = default);
}
