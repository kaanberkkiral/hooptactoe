using HoopTacToe.Application.Abstractions;

namespace HoopTacToe.Integration.Tests.TestDoubles;

/// <summary>Real time plus an offset: the running app keeps ticking normally while a test jumps ahead.</summary>
public sealed class ShiftedClock : IClock
{
    private long offsetTicks;

    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow.AddTicks(Interlocked.Read(ref offsetTicks));

    public void Advance(TimeSpan duration) => Interlocked.Add(ref offsetTicks, duration.Ticks);

    public Task Delay(TimeSpan duration, CancellationToken cancellationToken = default) => Task.Delay(duration, cancellationToken);
}
