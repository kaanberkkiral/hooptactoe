using System.Net.Security;
using System.Security.Cryptography.X509Certificates;
using HoopTacToe.Application.Abstractions.Email;
using HoopTacToe.Infrastructure.Email;
using HoopTacToe.Integration.Tests.TestDoubles;
using Microsoft.Extensions.Options;
using MimeKit;

namespace HoopTacToe.Integration.Tests;

public class EmailTransportTests
{
    private static readonly EmailMessage Message = new("kaanbk@example.com", "Reset your password", "text body", "<p>html body</p>");

    [Fact]
    public async Task WithoutAMailServer_TheEmailIsWrittenToThePickupFolder()
    {
        var folder = Directory.CreateTempSubdirectory("hooptactoe-mail-");
        try
        {
            var file = await Transport(new EmailOptions { PickupFolder = folder.FullName }).SendAsync(Message);

            using var mail = await MimeMessage.LoadAsync(file);
            Assert.Equal(("kaanbk@example.com", Message.Subject), (mail.To.Mailboxes.Single().Address, mail.Subject));
            Assert.Equal((Message.Text, Message.Html), (mail.TextBody.Trim(), mail.HtmlBody.Trim()));
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task WithoutAMailServerAndFolder_SendingFails() =>
        await Assert.ThrowsAsync<InvalidOperationException>(() => Transport(new EmailOptions()).SendAsync(Message));

    [Theory]
    [InlineData(SslPolicyErrors.None, X509ChainStatusFlags.NoError, true)]
    [InlineData(SslPolicyErrors.RemoteCertificateChainErrors, X509ChainStatusFlags.RevocationStatusUnknown | X509ChainStatusFlags.OfflineRevocation, true)]
    [InlineData(SslPolicyErrors.RemoteCertificateChainErrors, X509ChainStatusFlags.Revoked, false)]
    [InlineData(SslPolicyErrors.RemoteCertificateChainErrors, X509ChainStatusFlags.Revoked | X509ChainStatusFlags.OfflineRevocation, false)]
    [InlineData(SslPolicyErrors.RemoteCertificateChainErrors, X509ChainStatusFlags.UntrustedRoot | X509ChainStatusFlags.OfflineRevocation, false)]
    [InlineData(SslPolicyErrors.RemoteCertificateChainErrors, X509ChainStatusFlags.NoError, false)]
    [InlineData(SslPolicyErrors.RemoteCertificateNameMismatch | SslPolicyErrors.RemoteCertificateChainErrors, X509ChainStatusFlags.OfflineRevocation, false)]
    [InlineData(SslPolicyErrors.RemoteCertificateNotAvailable, X509ChainStatusFlags.NoError, false)]
    public void OnlyAnUnreachableRevocationList_IsTolerated(SslPolicyErrors errors, X509ChainStatusFlags status, bool trusted) =>
        Assert.Equal(trusted, EmailTransport.IsTrusted(errors, [status]));

    private static EmailTransport Transport(EmailOptions options) => new(Options.Create(options), new FakeClock());
}
