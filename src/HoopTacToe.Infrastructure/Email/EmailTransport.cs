using System.Net.Security;
using System.Security.Cryptography.X509Certificates;
using HoopTacToe.Application.Abstractions;
using HoopTacToe.Application.Abstractions.Email;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Options;
using MimeKit;

namespace HoopTacToe.Infrastructure.Email;

/// <summary>Delivers one e-mail: over SMTP, or as an .eml file when no mail server is configured.</summary>
internal sealed class EmailTransport(IOptions<EmailOptions> options, IClock clock)
{
    /// <summary>Returns where the e-mail went, for the log.</summary>
    public async Task<string> SendAsync(EmailMessage message, CancellationToken cancellationToken = default)
    {
        var settings = options.Value;
        using var mail = CreateMail(message, settings);

        if (settings.HasMailServer)
        {
            using var client = new SmtpClient
            {
                Timeout = settings.TimeoutSeconds * 1000,
                ServerCertificateValidationCallback = (_, _, chain, errors) =>
                    IsTrusted(errors, chain?.ChainStatus.Select(s => s.Status) ?? []),
            };
            await client.ConnectAsync(settings.Host, settings.Port, SecureSocketOptions.StartTls, cancellationToken);
            await client.AuthenticateAsync(settings.UserName!, settings.Password!, cancellationToken);
            await client.SendAsync(new SmtpSendRequest(mail), cancellationToken);
            await client.DisconnectAsync(true, cancellationToken);
            return settings.Host;
        }

        if (!string.IsNullOrWhiteSpace(settings.PickupFolder))
        {
            var folder = Directory.CreateDirectory(settings.PickupFolder).FullName;
            var file = Path.Combine(folder, $"{clock.UtcNow:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.eml");
            await mail.WriteToAsync(FormatOptions.Default, file, cancellationToken);
            return file;
        }

        throw new InvalidOperationException("No mail server is configured: set Email:UserName and Email:Password.");
    }

    /// <summary>
    /// Accepts a valid certificate also when the revocation list cannot be reached (some networks block it), like
    /// browsers do; MailKit would refuse it. A revoked, expired, untrusted or foreign certificate is still refused.
    /// </summary>
    internal static bool IsTrusted(SslPolicyErrors errors, IEnumerable<X509ChainStatusFlags> chainStatus)
    {
        const X509ChainStatusFlags Unreachable = X509ChainStatusFlags.RevocationStatusUnknown | X509ChainStatusFlags.OfflineRevocation;
        var problems = chainStatus.Aggregate(X509ChainStatusFlags.NoError, (all, status) => all | status);
        return errors == SslPolicyErrors.None
            || (errors == SslPolicyErrors.RemoteCertificateChainErrors
                && problems != X509ChainStatusFlags.NoError && (problems & ~Unreachable) == X509ChainStatusFlags.NoError);
    }

    private static MimeMessage CreateMail(EmailMessage message, EmailOptions settings)
    {
        var from = settings.FromAddress is { Length: > 0 } address ? address : settings.UserName is { Length: > 0 } user ? user : "noreply@localhost";
        var mail = new MimeMessage { Subject = message.Subject };
        mail.From.Add(new MailboxAddress(settings.FromName, from));
        mail.To.Add(MailboxAddress.Parse(message.To));
        mail.Body = new BodyBuilder { TextBody = message.Text, HtmlBody = message.Html }.ToMessageBody();
        return mail;
    }
}
