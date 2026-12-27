using System.Threading.Channels;
using HoopTacToe.Application.Abstractions;
using HoopTacToe.Application.Ratings;
using HoopTacToe.Domain.Rules;
using Microsoft.Extensions.Logging;

namespace HoopTacToe.Application.Matches;

/// <summary>
/// One running match in memory (SDD 3.6). Hub calls and timer callbacks are posted to the session's channel and a
/// single loop hands them to the <see cref="MatchEngine"/> one at a time, so the processing order is exactly the
/// receive order and the engine needs no locks. When the match ends, the result is saved and MatchFinished sent.
/// </summary>
internal sealed partial class MatchSession(
    MatchEngine engine,
    IClock clock,
    IMatchNotifier notifier,
    IMatchResultService results,
    Action<MatchSession> onCompleted,
    ILogger logger)
{
    private readonly Channel<MatchInput> inputs = Channel.CreateUnbounded<MatchInput>(new UnboundedChannelOptions { SingleReader = true });
    private readonly CancellationTokenSource timers = new();

    public MatchSetup Setup => engine.Setup;

    /// <summary>Read-only and fixed for the whole match, so it is safe to call outside the loop.</summary>
    public string? PhotoSource(int row, int col) => engine.PhotoSource(row, col);

    public Task Completion { get; private set; } = Task.CompletedTask;

    public void Start() => Completion = Task.Run(RunAsync);

    /// <summary>Queues an input; false once the match has ended.</summary>
    public bool Post(MatchInput input) => inputs.Writer.TryWrite(input);

    private async Task RunAsync()
    {
        try
        {
            await ApplyAsync(engine.Start(clock.UtcNow));
            await foreach (var input in inputs.Reader.ReadAllAsync())
            {
                EngineOutput output;
                try
                {
                    output = engine.Handle(input, clock.UtcNow);
                }
#pragma warning disable CA1031 // One bad input must not stop the match loop.
                catch (Exception ex)
#pragma warning restore CA1031
                {
                    LogInputFailed(ex, Setup.MatchId, input.GetType().Name);
                    continue;
                }

                await ApplyAsync(output);
                if (output.Outcome is { } outcome)
                {
                    await FinishAsync(outcome);
                    return;
                }
            }
        }
#pragma warning disable CA1031 // The session must always release its players.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            LogSessionFailed(ex, Setup.MatchId);
        }
        finally
        {
            inputs.Writer.TryComplete();
            await timers.CancelAsync();
            timers.Dispose();
            onCompleted(this);
        }
    }

    private async Task ApplyAsync(EngineOutput output)
    {
        foreach (var message in output.Messages)
        {
            await SendAsync(message.UserId, message.Name, message.Send);
        }

        foreach (var timer in output.Timers)
        {
            _ = RunTimerAsync(timer);
        }
    }

    private async Task RunTimerAsync(TimerRequest timer)
    {
        try
        {
            await clock.Delay(timer.Delay, timers.Token);
            inputs.Writer.TryWrite(timer.Input);
        }
        catch (OperationCanceledException)
        {
        }
        catch (ObjectDisposedException)
        {
        }
    }

    private async Task FinishAsync(MatchOutcome outcome)
    {
        inputs.Writer.TryComplete();

        IReadOnlyDictionary<int, RatingChange> changes = new Dictionary<int, RatingChange>();
        try
        {
            changes = await results.SaveAsync(Setup, outcome);
        }
#pragma warning disable CA1031 // Players still get their result if the database write fails.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            LogSaveFailed(ex, Setup.MatchId);
        }

        foreach (var player in new[] { Setup.X, Setup.O })
        {
            var newRating = changes.TryGetValue(player.UserId, out var change) ? change.Points : player.RatingBefore;
            var rank = RankTable.GetRank(newRating);
            var dto = new MatchFinishedDto(
                outcome.ResultFor(player.Mark), outcome.Status, outcome.EndReason, outcome.WinningLine,
                player.RatingBefore, newRating, rank.Name, rank.Stars);
            await SendAsync(player.UserId, nameof(IMatchClient.MatchFinished), c => c.MatchFinished(dto));
        }

        LogFinished(Setup.MatchId, outcome.Status, outcome.EndReason);
    }

    private async Task SendAsync(int userId, string name, Func<IMatchClient, Task> send)
    {
        try
        {
            await send(notifier.User(userId));
        }
#pragma warning disable CA1031 // A failed push to one client must not stop the match.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            LogSendFailed(ex, name, userId, Setup.MatchId);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Match {MatchId}: input {Input} failed")]
    private partial void LogInputFailed(Exception exception, int matchId, string input);

    [LoggerMessage(Level = LogLevel.Error, Message = "Match {MatchId}: session loop failed")]
    private partial void LogSessionFailed(Exception exception, int matchId);

    [LoggerMessage(Level = LogLevel.Error, Message = "Match {MatchId}: result could not be saved")]
    private partial void LogSaveFailed(Exception exception, int matchId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Sending {Message} to user {UserId} in match {MatchId} failed")]
    private partial void LogSendFailed(Exception exception, string message, int userId, int matchId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Match {MatchId} ended: {Status} ({Reason})")]
    private partial void LogFinished(int matchId, Domain.Enums.MatchStatus status, Domain.Enums.EndReason? reason);
}
