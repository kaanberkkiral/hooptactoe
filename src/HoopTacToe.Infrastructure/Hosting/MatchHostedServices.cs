using HoopTacToe.Application.Abstractions;
using HoopTacToe.Application.Abstractions.Persistence;
using HoopTacToe.Application.Matches;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace HoopTacToe.Infrastructure.Hosting;

/// <summary>
/// Start-up recovery (SDD 3.7): matches live only in memory, so any match still Running in the database was cut off
/// by a restart and is marked Cancelled (no rating change). Runs before the app accepts requests.
/// </summary>
internal sealed partial class RunningMatchRecovery(IServiceScopeFactory scopes, ILogger<RunningMatchRecovery> logger) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var cancelled = await scope.ServiceProvider.GetRequiredService<IMatchRepository>().MarkRunningAsCancelledAsync(cancellationToken);
            if (cancelled > 0)
            {
                LogCancelled(cancelled);
            }
        }
#pragma warning disable CA1031 // Start-up must survive a database outage (the health endpoint reports it).
        catch (Exception ex)
#pragma warning restore CA1031
        {
            LogFailed(ex);
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    [LoggerMessage(Level = LogLevel.Warning, Message = "{Count} matches left running by a previous run were cancelled")]
    private partial void LogCancelled(int count);

    [LoggerMessage(Level = LogLevel.Error, Message = "Running matches could not be checked at start-up")]
    private partial void LogFailed(Exception exception);
}

/// <summary>
/// Graceful shutdown: running matches are cancelled (no rating change, PROJECT.md §3.7), saved and both players get
/// MatchFinished before the web server stops. Registered after the web server, so it stops first.
/// </summary>
internal sealed partial class MatchShutdownService(IMatchRegistry registry, ILogger<MatchShutdownService> logger) : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        var running = registry.RunningCount;
        if (running == 0)
        {
            return;
        }

        LogStopping(running);
        try
        {
            await registry.ShutdownAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            LogTimedOut(); // start-up recovery cancels whatever was not saved
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Server stopping: cancelling {Count} running matches")]
    private partial void LogStopping(int count);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Shutdown timed out before every match was saved")]
    private partial void LogTimedOut();
}

/// <summary>Drives matchmaking: every tick waiting players are re-paired with wider windows and get a QueueStatus.</summary>
internal sealed partial class MatchmakingTicker(
    IMatchmakingService matchmaking,
    IClock clock,
    IOptions<MatchmakingOptions> options,
    ILogger<MatchmakingTicker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await clock.Delay(TimeSpan.FromSeconds(options.Value.TickSeconds), stoppingToken);
                await matchmaking.TickAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
#pragma warning disable CA1031 // Matchmaking keeps ticking after an unexpected error.
            catch (Exception ex)
#pragma warning restore CA1031
            {
                LogTickFailed(ex);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Matchmaking tick failed")]
    private partial void LogTickFailed(Exception exception);
}
