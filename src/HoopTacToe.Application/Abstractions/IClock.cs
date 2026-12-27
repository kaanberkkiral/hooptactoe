namespace HoopTacToe.Application.Abstractions;

/// <summary>Time source for timers and timestamps; replaced by a fake clock in tests.</summary>
public interface IClock
{
    DateTimeOffset UtcNow { get; }

    Task Delay(TimeSpan duration, CancellationToken cancellationToken = default);
}
