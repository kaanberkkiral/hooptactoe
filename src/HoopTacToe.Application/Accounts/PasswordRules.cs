using HoopTacToe.Application.Abstractions.Identity;

namespace HoopTacToe.Application.Accounts;

/// <summary>Checks of a new password, the same for registration and password reset.</summary>
internal static class PasswordRules
{
    public static IEnumerable<AccountError> Validate(string? password, string? confirmPassword, AccountOptions options)
    {
        if ((password ?? string.Empty).Length < options.PasswordMinLength)
        {
            yield return new(AccountField.Password, $"Password must be at least {options.PasswordMinLength} characters.");
        }

        if (password != confirmPassword)
        {
            yield return new(AccountField.ConfirmPassword, "The passwords do not match.");
        }
    }
}
