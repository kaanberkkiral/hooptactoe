using HoopTacToe.Application.Abstractions;
using HoopTacToe.Application.Abstractions.Persistence;
using HoopTacToe.Application.Matches;
using HoopTacToe.Application.Players;
using HoopTacToe.Application.Tests.Accounts;
using HoopTacToe.Application.Tests.Game;
using HoopTacToe.Domain.Entities;
using HoopTacToe.Domain.Enums;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace HoopTacToe.Application.Tests.Matches;

public class MatchmakingServiceTests
{
    private readonly FakeRegistry registry = new();
    private readonly FakeRatingRepository ratings = new();
    private readonly ManualClock clock = new();
    private readonly RecordingNotifier notifier = new();

    [Fact]
    public async Task TwoPlayersWithinTheWindow_ArePairedAtOnce()
    {
        var service = Service();
        Rate(1, 800);
        Rate(2, 840);

        Assert.Equal(JoinQueueResult.Queued, await service.JoinAsync(1, DifficultyMode.Easy));
        Assert.Equal(JoinQueueResult.Queued, await service.JoinAsync(2, DifficultyMode.Easy));

        Assert.Equal((1, 2, DifficultyMode.Easy), Assert.Single(registry.Started));
    }

    [Fact]
    public async Task TheWindowWidensEveryFifteenSeconds()
    {
        var service = Service();
        Rate(1, 800);
        Rate(2, 920);
        await service.JoinAsync(1, DifficultyMode.Hard);
        await service.JoinAsync(2, DifficultyMode.Hard);

        clock.Advance(TimeSpan.FromSeconds(29));
        await service.TickAsync(); // window 100 < 120
        Assert.Empty(registry.Started);
        Assert.Equal(29, notifier.Statuses.Last(s => s.UserId == 1).Seconds);

        clock.Advance(TimeSpan.FromSeconds(1));
        await service.TickAsync(); // window 150
        Assert.Single(registry.Started);
    }

    [Fact]
    public async Task ThePlayerWithTheClosestRating_IsChosen()
    {
        var service = Service();
        Rate(1, 800);
        Rate(2, 900);
        Rate(3, 1000);
        Rate(4, 880);
        foreach (var user in new[] { 1, 2, 3 })
        {
            await service.JoinAsync(user, DifficultyMode.Medium);
        }

        await service.JoinAsync(4, DifficultyMode.Medium);

        Assert.Equal((2, 4, DifficultyMode.Medium), Assert.Single(registry.Started));
    }

    [Fact]
    public async Task ModesHaveSeparateQueues_AndJoiningAnotherModeMovesThePlayer()
    {
        var service = Service();
        Rate(1, 800);
        Rate(2, 800);
        await service.JoinAsync(1, DifficultyMode.Easy);
        await service.JoinAsync(2, DifficultyMode.Hard);
        Assert.Empty(registry.Started);

        await service.JoinAsync(1, DifficultyMode.Hard);

        Assert.Equal((2, 1, DifficultyMode.Hard), Assert.Single(registry.Started)); // the longer waiting player first
    }

    [Fact]
    public async Task Cancel_LeavesTheQueue_AndIsIgnoredOnceMatched()
    {
        var service = Service();
        Rate(1, 800);
        Rate(2, 800);
        Rate(3, 800);
        await service.JoinAsync(1, DifficultyMode.Easy);

        Assert.True(service.Cancel(1));
        await service.JoinAsync(2, DifficultyMode.Easy);
        Assert.Empty(registry.Started);

        await service.JoinAsync(3, DifficultyMode.Easy);
        Assert.False(service.Cancel(3)); // already matched (RAD UC-06 2a)
    }

    [Fact]
    public async Task Join_IsRefused_WithoutDataInAMatchOrWhenFull()
    {
        Rate(1, 800);
        Assert.Equal(JoinQueueResult.NoPlayerData, await Service(PlayerIndex.Empty).JoinAsync(1, DifficultyMode.Easy));

        registry.Playing.Add(1);
        Assert.Equal(JoinQueueResult.InMatch, await Service().JoinAsync(1, DifficultyMode.Easy));

        registry.Playing.Clear();
        registry.Running = 100;
        Assert.Equal(JoinQueueResult.ServerBusy, await Service().JoinAsync(1, DifficultyMode.Easy));

        registry.Running = 0;
        var service = Service();
        await service.JoinAsync(1, DifficultyMode.Easy);
        Assert.Equal(JoinQueueResult.AlreadyQueued, await service.JoinAsync(1, DifficultyMode.Easy));
    }

    [Fact]
    public async Task FailedMatchStart_PutsBothPlayersBack()
    {
        var service = Service();
        Rate(1, 800);
        Rate(2, 800);
        registry.FailNext = true;

        await service.JoinAsync(1, DifficultyMode.Easy);
        await service.JoinAsync(2, DifficultyMode.Easy);
        Assert.Empty(registry.Started);

        await service.TickAsync();
        Assert.Single(registry.Started);
    }

    private void Rate(int userId, int points)
    {
        foreach (var mode in Enum.GetValues<DifficultyMode>())
        {
            ratings.Ratings.Add(new Rating { UserId = userId, Mode = mode, Points = points });
        }
    }

    private MatchmakingService Service(PlayerIndex? index = null)
    {
        var scopes = new ServiceCollection().AddScoped<IRatingRepository>(_ => ratings).BuildServiceProvider()
            .GetRequiredService<IServiceScopeFactory>();
        return new MatchmakingService(
            registry,
            TestIndex.ProviderFor(index ?? TestIndex.Full().Build()),
            scopes,
            clock,
            notifier,
            Options.Create(new MatchmakingOptions()),
            NullLogger<MatchmakingService>.Instance);
    }

    private sealed class FakeRegistry : IMatchRegistry
    {
        public List<(int A, int B, DifficultyMode Mode)> Started { get; } = [];

        public HashSet<int> Playing { get; } = [];

        public int Running { get; set; }

        public bool FailNext { get; set; }

        public int RunningCount => Running;

        public bool IsInRunningMatch(int userId, DifficultyMode? mode = null) => Playing.Contains(userId);

        public int? GetMatchId(int userId) => null;

        public Task<int> StartAsync(int userA, int userB, DifficultyMode mode, CancellationToken cancellationToken = default)
        {
            if (FailNext)
            {
                FailNext = false;
                throw new InvalidOperationException("grid failed");
            }

            Started.Add((userA, userB, mode));
            return Task.FromResult(Started.Count);
        }

        public bool Post(int userId, int matchId, MatchInput input) => false;

        public void UserDisconnected(int userId)
        {
        }

        public Task ForfeitAsync(int userId, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public string? GetPhotoSource(int userId, int matchId, int row, int col) => null;

        public Task ShutdownAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    }
}

/// <summary>Time moves only when told; <see cref="Delay"/> completes once time has passed its due moment.</summary>
internal sealed class ManualClock : IClock
{
    private readonly List<(DateTimeOffset Due, TaskCompletionSource Done)> waiting = [];
    private readonly Lock gate = new();

    public DateTimeOffset UtcNow { get; private set; } = new(2026, 11, 1, 12, 0, 0, TimeSpan.Zero);

    public void Advance(TimeSpan duration)
    {
        List<TaskCompletionSource> due;
        lock (gate)
        {
            UtcNow += duration;
            due = waiting.Where(w => w.Due <= UtcNow).Select(w => w.Done).ToList();
            waiting.RemoveAll(w => w.Due <= UtcNow);
        }

        due.ForEach(d => d.TrySetResult());
    }

    public Task Delay(TimeSpan duration, CancellationToken cancellationToken = default)
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (gate)
        {
            waiting.Add((UtcNow + duration, done));
        }

        cancellationToken.Register(() => done.TrySetCanceled(cancellationToken));
        return done.Task;
    }
}

/// <summary>Records QueueStatus and every other message per user.</summary>
internal sealed class RecordingNotifier : IMatchNotifier
{
    private readonly Lock gate = new();

    public List<(int UserId, int Seconds)> Statuses { get; } = [];

    public List<(int UserId, string Name, object? Payload)> Messages { get; } = [];

    public IMatchClient User(int userId) => new Client(this, userId);

    public List<(int UserId, string Name, object? Payload)> Snapshot()
    {
        lock (gate)
        {
            return Messages.ToList();
        }
    }

    private void Add(int userId, string name, object? payload)
    {
        lock (gate)
        {
            Messages.Add((userId, name, payload));
        }
    }

    private sealed class Client(RecordingNotifier owner, int userId) : IMatchClient
    {
        public Task QueueStatus(int waitSeconds)
        {
            owner.Statuses.Add((userId, waitSeconds));
            return Done(nameof(QueueStatus), waitSeconds);
        }

        public Task MatchFound(MatchStateDto state) => Done(nameof(MatchFound), state);

        public Task CoinFlip(int firstPickerUserId) => Done(nameof(CoinFlip), firstPickerUserId);

        public Task PickRequested(int pickerUserId, int questionSeq, DateTimeOffset deadline) => Done(nameof(PickRequested), (pickerUserId, questionSeq));

        public Task QuestionOpened(QuestionDto question) => Done(nameof(QuestionOpened), question);

        public Task AnswerRejected(string reason) => Done(nameof(AnswerRejected), reason);

        public Task PenaltyStarted(DateTimeOffset until) => Done(nameof(PenaltyStarted), until);

        public Task PlayersUnlocked() => Done(nameof(PlayersUnlocked), null);

        public Task CellClaimed(CellResultDto result) => Done(nameof(CellClaimed), result);

        public Task CellNeutral(CellResultDto result) => Done(nameof(CellNeutral), result);

        public Task OpponentDisconnected(int graceSeconds) => Done(nameof(OpponentDisconnected), graceSeconds);

        public Task OpponentReconnected() => Done(nameof(OpponentReconnected), null);

        public Task StateSync(MatchStateDto state) => Done(nameof(StateSync), state);

        public Task MatchFinished(MatchFinishedDto result) => Done(nameof(MatchFinished), result);

        private Task Done(string name, object? payload)
        {
            owner.Add(userId, name, payload);
            return Task.CompletedTask;
        }
    }
}
