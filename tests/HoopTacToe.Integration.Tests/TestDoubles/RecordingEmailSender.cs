using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using HoopTacToe.Application.Abstractions.Email;

namespace HoopTacToe.Integration.Tests.TestDoubles;

/// <summary>Keeps e-mails instead of sending them.</summary>
public sealed partial class RecordingEmailSender : IEmailSender
{
    private readonly ConcurrentQueue<EmailMessage> sent = new();

    public IReadOnlyCollection<EmailMessage> Sent => sent;

    public void Enqueue(EmailMessage message) => sent.Enqueue(message);

    /// <summary>User id and token of the link in the last e-mail.</summary>
    public (int UserId, string Token) LastLink()
    {
        var link = Link().Match(sent.Last().Text);
        Assert.True(link.Success, "The e-mail has no reset link.");
        return (int.Parse(link.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture), link.Groups[2].Value);
    }

    [GeneratedRegex(@"#/reset-password/(\d+)/([\w-]+)")]
    private static partial Regex Link();
}
