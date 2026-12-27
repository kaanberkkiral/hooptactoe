using System.Threading.Channels;
using HoopTacToe.Application.Abstractions.Email;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace HoopTacToe.Infrastructure.Email;

/// <summary>
/// Queue and sender in one hosted service. Addresses and contents are never logged: a reset link in a log file would
/// open the account to everyone who can read the log.
/// </summary>
internal sealed partial class BackgroundEmailSender(EmailTransport transport, ILogger<BackgroundEmailSender> logger) : BackgroundService, IEmailSender
{
    private const int Capacity = 200;

    private readonly Channel<EmailMessage> queue = Channel.CreateBounded<EmailMessage>(new BoundedChannelOptions(Capacity) { SingleReader = true });

    public void Enqueue(EmailMessage message)
    {
        if (!queue.Writer.TryWrite(message))
        {
            LogQueueFull();
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var message in queue.Reader.ReadAllAsync(stoppingToken))
        {
            try
            {
                LogSent(await transport.SendAsync(message, stoppingToken));
            }
#pragma warning disable CA1031 // One failed e-mail must not stop the others; the user can ask for a new one.
            catch (Exception ex) when (ex is not OperationCanceledException || !stoppingToken.IsCancellationRequested)
#pragma warning restore CA1031
            {
                LogFailed(ex);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "E-mail delivered to {Target}")]
    private partial void LogSent(string target);

    [LoggerMessage(Level = LogLevel.Error, Message = "An e-mail could not be sent")]
    private partial void LogFailed(Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "The e-mail queue is full; an e-mail was dropped")]
    private partial void LogQueueFull();
}
