using System.Globalization;
using HoopTacToe.Application.Abstractions.Identity;
using Microsoft.AspNetCore.Identity;

namespace HoopTacToe.Persistence.Identity;

internal sealed class PasswordResetStore(UserManager<AppUser> userManager) : IPasswordResetStore
{
    public async Task<string> CreateTokenAsync(int userId, PasswordResetStep step, CancellationToken cancellationToken = default)
    {
        var user = await FindActiveAsync(userId) ?? throw new InvalidOperationException($"User {userId} is not active.");
        return await userManager.GenerateUserTokenAsync(user, PasswordResetTokenProvider.Name, Purpose(step));
    }

    public async Task<bool> IsValidAsync(int userId, PasswordResetStep step, string token, CancellationToken cancellationToken = default) =>
        await FindActiveAsync(userId) is { } user
        && await userManager.VerifyUserTokenAsync(user, PasswordResetTokenProvider.Name, Purpose(step), token);

    public async Task<PasswordResetStatus> ResetAsync(int userId, string token, string newPassword, CancellationToken cancellationToken = default)
    {
        if (await FindActiveAsync(userId) is not { } user)
        {
            return PasswordResetStatus.InvalidToken;
        }

        // Also renews the security stamp: used links, open forms and existing sign-in cookies stop working.
        var result = await userManager.ResetPasswordAsync(user, token, newPassword);
        if (!result.Succeeded)
        {
            // A concurrency failure means that the same form was saved twice at once; the first one counts.
            return result.Errors.Any(e => e.Code is nameof(IdentityErrorDescriber.InvalidToken) or nameof(IdentityErrorDescriber.ConcurrencyFailure))
                ? PasswordResetStatus.InvalidToken
                : PasswordResetStatus.RejectedPassword;
        }

        await userManager.SetLockoutEndDateAsync(user, null);
        await userManager.ResetAccessFailedCountAsync(user);
        return PasswordResetStatus.Changed;
    }

    private async Task<AppUser?> FindActiveAsync(int userId) =>
        await userManager.FindByIdAsync(userId.ToString(CultureInfo.InvariantCulture)) is { IsActive: true } user ? user : null;

    private static string Purpose(PasswordResetStep step) =>
        step == PasswordResetStep.Link ? PasswordResetTokenProvider.LinkPurpose : UserManager<AppUser>.ResetPasswordTokenPurpose;
}
