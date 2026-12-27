using System.Globalization;
using System.Net;
using HoopTacToe.Application.Abstractions.Email;
using HoopTacToe.Application.Abstractions.Identity;
using Microsoft.Extensions.Options;

namespace HoopTacToe.Application.Accounts;

public sealed record ResetPasswordRequest(int UserId, string? Token, string? Password, string? ConfirmPassword);

/// <summary>Answer to every request for a link: how long a link is valid.</summary>
public sealed record PasswordResetRequestedDto(int ExpiresInSeconds);

/// <summary>The opened reset form: the token to save the password with and how long it is valid.</summary>
public sealed record PasswordResetFormDto(string Token, int ExpiresInSeconds);

/// <summary>Result of saving the new password; <paramref name="LinkExpired"/> asks the user to start again.</summary>
public sealed record PasswordResetResult(bool LinkExpired, IReadOnlyList<AccountError> Errors)
{
    public bool Succeeded => !LinkExpired && Errors.Count == 0;
}

/// <summary>Forgotten password: e-mailed link → form → new password.</summary>
public interface IPasswordResetService
{
    /// <summary>E-mails a link if an active account has this address. The caller is never told whether it does.</summary>
    Task<PasswordResetRequestedDto> RequestAsync(string? email, CancellationToken cancellationToken = default);

    /// <summary>Opens the form of an e-mailed link; null if the link is invalid, used or too old.</summary>
    Task<PasswordResetFormDto?> OpenAsync(int userId, string? token, CancellationToken cancellationToken = default);

    Task<PasswordResetResult> ResetAsync(ResetPasswordRequest request, CancellationToken cancellationToken = default);
}

internal sealed class PasswordResetService(
    IUserAccountStore accounts,
    IPasswordResetStore store,
    IEmailSender sender,
    IUserConnections connections,
    IOptions<PasswordResetOptions> options,
    IOptions<AccountOptions> accountOptions) : IPasswordResetService
{
    public async Task<PasswordResetRequestedDto> RequestAsync(string? email, CancellationToken cancellationToken = default)
    {
        var account = string.IsNullOrWhiteSpace(email) ? null : await accounts.FindByEmailAsync(email, cancellationToken);
        if (account is { IsActive: true, Email: { } address })
        {
            await SendLinkAsync(account, address, cancellationToken);
        }

        return new PasswordResetRequestedDto(options.Value.LinkSeconds);
    }

    private async Task SendLinkAsync(UserAccount account, string address, CancellationToken cancellationToken)
    {
        var token = await store.CreateTokenAsync(account.Id, PasswordResetStep.Link, cancellationToken);

        // The token is in the fragment, which browsers do not send to servers or in Referer headers.
        var id = account.Id.ToString(CultureInfo.InvariantCulture);
        var link = $"{options.Value.PublicUrl.TrimEnd('/')}/#/reset-password/{id}/{token}";
        sender.Enqueue(CreateMessage(address, account.UserName, link));
    }

    public async Task<PasswordResetFormDto?> OpenAsync(int userId, string? token, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(token) || !await store.IsValidAsync(userId, PasswordResetStep.Link, token, cancellationToken))
        {
            return null;
        }

        return new PasswordResetFormDto(
            await store.CreateTokenAsync(userId, PasswordResetStep.Form, cancellationToken), options.Value.FormSeconds);
    }

    public async Task<PasswordResetResult> ResetAsync(ResetPasswordRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var errors = PasswordRules.Validate(request.Password, request.ConfirmPassword, accountOptions.Value).ToList();
        if (errors.Count > 0)
        {
            return new PasswordResetResult(false, errors);
        }

        var status = await store.ResetAsync(request.UserId, request.Token ?? string.Empty, request.Password!, cancellationToken);
        if (status == PasswordResetStatus.Changed)
        {
            connections.Disconnect(request.UserId); // whoever was signed in has to sign in again
        }

        return status switch
        {
            PasswordResetStatus.Changed => new PasswordResetResult(false, []),
            PasswordResetStatus.RejectedPassword => new PasswordResetResult(false, [new(AccountField.Password, "This password cannot be used.")]),
            _ => new PasswordResetResult(true, []),
        };
    }

    private EmailMessage CreateMessage(string to, string userName, string link)
    {
        var validity = options.Value.LinkSeconds % 60 == 0
            ? $"{options.Value.LinkSeconds / 60} minutes"
            : $"{options.Value.LinkSeconds} seconds";

        var text = $"""
            Hello {userName},

            Someone asked to reset the password of your HoopTacToe account. Open this link within {validity} to choose a new one:

            {link}

            If it was not you, ignore this e-mail: your password stays the same.
            """;

        var html = $"""
            <div style="font-family:Arial,sans-serif;max-width:480px;margin:auto;color:#1b2a4a">
              <h2>Reset your password</h2>
              <p>Hello {WebUtility.HtmlEncode(userName)},</p>
              <p>Someone asked to reset the password of your HoopTacToe account. The button works for <b>{validity}</b>.</p>
              <p style="margin:28px 0"><a href="{WebUtility.HtmlEncode(link)}" style="background:#f28c28;color:#1b1004;padding:14px 24px;border-radius:8px;font-weight:bold;text-decoration:none">Choose a new password</a></p>
              <p style="color:#667">If it was not you, ignore this e-mail: your password stays the same.</p>
            </div>
            """;

        return new EmailMessage(to, "Reset your HoopTacToe password", text, html);
    }
}
