using HoopTacToe.Application.Players;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace HoopTacToe.Infrastructure.Hosting;

/// <summary>
/// Loads the in-memory <see cref="PlayerIndex"/> after start-up. A failure (e.g. database down) is logged and the
/// app keeps running with an empty index; the health endpoint then reports that no player data is loaded.
/// </summary>
internal sealed partial class PlayerIndexInitializer(IPlayerIndexProvider provider, ILogger<PlayerIndexInitializer> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            var index = await provider.ReloadAsync(stoppingToken);
            LogLoaded(index.Players.Count, index.Pairs.Count);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
#pragma warning disable CA1031 // Start-up must survive any data-access failure.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            LogFailed(ex);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Player index loaded: {Players} players, {Pairs} franchise pairs")]
    private partial void LogLoaded(int players, int pairs);

    [LoggerMessage(Level = LogLevel.Error, Message = "Player index could not be loaded; the game has no player data")]
    private partial void LogFailed(Exception exception);
}
