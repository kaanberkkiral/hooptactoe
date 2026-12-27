using HoopTacToe.Application.Matches;
using HoopTacToe.Application.Ratings;
using HoopTacToe.Domain.Enums;
using Microsoft.Extensions.Logging.Abstractions;
using static HoopTacToe.Application.Tests.Matches.EngineHarness;

namespace HoopTacToe.Application.Tests.Matches;

public class MatchSessionTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    private readonly ManualClock clock = new();
    private readonly RecordingNotifier notifier = new();
    private readonly FakeResults results = new();

    [Fact]
    public async Task Timers_DriveTheMatch_AndTheEndIsSavedOnce()
    {
        var completed = new TaskCompletionSource();
        var session = NewSession(DifficultyMode.Medium, _ => completed.TrySetResult());
        session.Start();

        await WaitForAsync(nameof(IMatchClient.MatchFound), count: 2);
        clock.Advance(TimeSpan.FromSeconds(5));
        await WaitForAsync(nameof(IMatchClient.CoinFlip), count: 2);
        clock.Advance(TimeSpan.FromSeconds(3));
        await WaitForAsync(nameof(IMatchClient.PickRequested), count: 2);

        Assert.True(session.Post(new LeaveInput(UserX)));
        await completed.Task.WaitAsync(Timeout);

        var finished = notifier.Snapshot().Where(m => m.Name == nameof(IMatchClient.MatchFinished)).ToList();
        Assert.Equal(2, finished.Count);
        var forX = (MatchFinishedDto)finished.Single(m => m.UserId == UserX).Payload!;
        var forO = (MatchFinishedDto)finished.Single(m => m.UserId == UserO).Payload!;
        Assert.Equal((MatchResult.Loss, EndReason.Forfeit, 800, 800), (forX.Result, forX.EndReason, forX.OldRating, forX.NewRating));
        Assert.Equal((MatchResult.Win, 900, 920, "Rookie", 3), (forO.Result, forO.OldRating, forO.NewRating, forO.Rank, forO.Stars));
        Assert.Equal(1, results.Saves);
        Assert.False(session.Post(new LeaveInput(UserO))); // the session is closed
    }

    [Fact]
    public async Task ASaveFailure_StillReleasesThePlayersWithTheirOldRating()
    {
        results.Fail = true;
        var completed = new TaskCompletionSource();
        var session = NewSession(DifficultyMode.Easy, _ => completed.TrySetResult());
        session.Start();
        await WaitForAsync(nameof(IMatchClient.MatchFound), count: 2);

        session.Post(new LeaveInput(UserO));
        await completed.Task.WaitAsync(Timeout);

        var forX = (MatchFinishedDto)notifier.Snapshot().Single(m => m.UserId == UserX && m.Name == nameof(IMatchClient.MatchFinished)).Payload!;
        Assert.Equal((MatchResult.Win, 800, 800), (forX.Result, forX.OldRating, forX.NewRating));
    }

    private MatchSession NewSession(DifficultyMode mode, Action<MatchSession> onCompleted) =>
        new(new EngineHarness(mode).Engine, clock, notifier, results, onCompleted, NullLogger.Instance);

    private async Task WaitForAsync(string name, int count)
    {
        var until = DateTime.UtcNow + Timeout;
        while (notifier.Snapshot().Count(m => m.Name == name) < count)
        {
            if (DateTime.UtcNow > until)
            {
                throw new TimeoutException($"{name} was not sent {count} times.");
            }

            await Task.Delay(10);
        }
    }

    private sealed class FakeResults : IMatchResultService
    {
        public int Saves { get; private set; }

        public bool Fail { get; set; }

        public Task<IReadOnlyDictionary<int, RatingChange>> SaveAsync(MatchSetup setup, MatchOutcome outcome, CancellationToken cancellationToken = default)
        {
            if (Fail)
            {
                throw new InvalidOperationException("database down");
            }

            Saves++;
            return Task.FromResult<IReadOnlyDictionary<int, RatingChange>>(new Dictionary<int, RatingChange>
            {
                [UserX] = new(800, 0, false),
                [UserO] = new(920, 20, false),
            });
        }
    }
}
