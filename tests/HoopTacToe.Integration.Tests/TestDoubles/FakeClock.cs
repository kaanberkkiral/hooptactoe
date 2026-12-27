using HoopTacToe.Application.Abstractions;

namespace HoopTacToe.Integration.Tests.TestDoubles;

/// <summary>Manually advanced clock; <see cref="Delay"/> completes immediately and moves time forward.</summary>
public sealed class FakeClock(DateTimeOffset start) : IClock
{
    public FakeClock()
        : this(new DateTimeOffset(2026, 11, 1, 12, 0, 0, TimeSpan.Zero))
    {
    }

    public DateTimeOffset UtcNow { get; private set; } = start;

    public void Advance(TimeSpan duration) => UtcNow += duration;

    public Task Delay(TimeSpan duration, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Advance(duration);
        return Task.CompletedTask;
    }
}
