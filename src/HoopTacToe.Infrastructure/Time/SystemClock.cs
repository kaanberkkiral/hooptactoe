using HoopTacToe.Application.Abstractions;

namespace HoopTacToe.Infrastructure.Time;

/// <summary>Real clock backed by a <see cref="TimeProvider"/> (normally <see cref="TimeProvider.System"/>).</summary>
public sealed class SystemClock(TimeProvider timeProvider) : IClock
{
    public DateTimeOffset UtcNow => timeProvider.GetUtcNow();

    public Task Delay(TimeSpan duration, CancellationToken cancellationToken = default) =>
        Task.Delay(duration, timeProvider, cancellationToken);
}
