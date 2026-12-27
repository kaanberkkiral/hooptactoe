using System.Globalization;
using System.Security.Cryptography;
using HoopTacToe.Application.Abstractions;
using HoopTacToe.Application.Accounts;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace HoopTacToe.Persistence.Identity;

/// <summary>
/// Encrypted, signed tokens with an expiry, bound to the user, the step and the security stamp. Like Identity's own data
/// protection provider, but with a lifetime per step and <see cref="IClock"/> as its time source.
/// </summary>
internal sealed class PasswordResetTokenProvider(
    IDataProtectionProvider protection, IClock clock, IOptions<PasswordResetOptions> options) : IUserTwoFactorTokenProvider<AppUser>
{
    public const string Name = "PasswordReset";

    /// <summary>Purpose of the e-mailed link; the form uses Identity's own reset purpose.</summary>
    public const string LinkPurpose = "ResetPasswordLink";

    private readonly IDataProtector protector = protection.CreateProtector("HoopTacToe.PasswordReset.v1");

    public async Task<string> GenerateAsync(string purpose, UserManager<AppUser> manager, AppUser user)
    {
        var seconds = purpose == LinkPurpose ? options.Value.LinkSeconds : options.Value.FormSeconds;
        var expires = clock.UtcNow.AddSeconds(seconds).UtcTicks.ToString(CultureInfo.InvariantCulture);
        return protector.Protect($"{expires}|{await BindingAsync(purpose, manager, user)}");
    }

    public async Task<bool> ValidateAsync(string purpose, string token, UserManager<AppUser> manager, AppUser user)
    {
        string content;
        try
        {
            content = protector.Unprotect(token);
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException)
        {
            return false;
        }

        var parts = content.Split('|', 2);
        return parts.Length == 2
            && long.TryParse(parts[0], CultureInfo.InvariantCulture, out var expires)
            && clock.UtcNow.UtcTicks < expires
            && parts[1] == await BindingAsync(purpose, manager, user);
    }

    public Task<bool> CanGenerateTwoFactorTokenAsync(UserManager<AppUser> manager, AppUser user) => Task.FromResult(false);

    private static async Task<string> BindingAsync(string purpose, UserManager<AppUser> manager, AppUser user) =>
        $"{await manager.GetUserIdAsync(user)}|{purpose}|{await manager.GetSecurityStampAsync(user)}";
}
