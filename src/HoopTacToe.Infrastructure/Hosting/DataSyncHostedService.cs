using System.Globalization;
using HoopTacToe.Application.Abstractions;
using HoopTacToe.Application.Sync;
using HoopTacToe.Domain.Enums;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace HoopTacToe.Infrastructure.Hosting;

/// <summary>Runs the current-season sync once a day at <see cref="DataSyncOptions.DailyAtUtc"/> (UC-15, scheduler).</summary>
internal sealed partial class DataSyncHostedService(
    IDataSyncService sync,
    IClock clock,
    IOptions<DataSyncOptions> options,
    ILogger<DataSyncHostedService> logger) : BackgroundService
{
    /// <summary>The next daily run after <paramref name="now"/>.</summary>
    public static DateTimeOffset NextRun(DateTimeOffset now, string dailyAtUtc)
    {
        var time = TimeOnly.ParseExact(dailyAtUtc, "HH:mm", CultureInfo.InvariantCulture);
        var today = new DateTimeOffset(DateOnly.FromDateTime(now.UtcDateTime).ToDateTime(time), TimeSpan.Zero);
        return today > now ? today : today.AddDays(1);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.DailyEnabled)
        {
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var next = NextRun(clock.UtcNow, options.Value.DailyAtUtc);
                LogScheduled(next);
                await clock.Delay(next - clock.UtcNow, stoppingToken);
                var result = await sync.SynchronizeAsync(SyncTrigger.Scheduled, stoppingToken);
                if (result is null)
                {
                    LogBusy();
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
#pragma warning disable CA1031 // The schedule continues tomorrow.
            catch (Exception ex)
#pragma warning restore CA1031
            {
                LogFailed(ex);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Next current-season sync at {Next}")]
    private partial void LogScheduled(DateTimeOffset next);

    [LoggerMessage(Level = LogLevel.Information, Message = "Scheduled sync skipped: another sync is running")]
    private partial void LogBusy();

    [LoggerMessage(Level = LogLevel.Error, Message = "Scheduled sync crashed")]
    private partial void LogFailed(Exception exception);
}
