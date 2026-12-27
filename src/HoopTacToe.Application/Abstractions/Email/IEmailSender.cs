namespace HoopTacToe.Application.Abstractions.Email;

public sealed record EmailMessage(string To, string Subject, string Text, string Html);

/// <summary>
/// Sends e-mails in the background (implemented in Infrastructure). The caller never waits for the mail server, so the
/// response time does not reveal whether an address has an account.
/// </summary>
public interface IEmailSender
{
    void Enqueue(EmailMessage message);
}
