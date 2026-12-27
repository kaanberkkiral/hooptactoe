using HoopTacToe.Application.Abstractions;
using HoopTacToe.Application.Game;
using HoopTacToe.Application.Matches;
using HoopTacToe.Application.Players;
using HoopTacToe.Application.Tests.Game;
using HoopTacToe.Domain.Enums;
using Microsoft.Extensions.Options;

namespace HoopTacToe.Application.Tests.Matches;

/// <summary>Drives a <see cref="MatchEngine"/> step by step: records every message and fires timers on demand.</summary>
internal sealed class EngineHarness
{
    public const int UserX = 101;
    public const int UserO = 202;

    private readonly List<(DateTimeOffset Due, TimerInput Input)> timers = [];

    public EngineHarness(DifficultyMode mode, int seed = 1, GameOptions? options = null)
    {
        Options = options ?? new GameOptions();
        Index = TestIndex.Full().Build();
        Grid = new GridGenerator(TestIndex.ProviderFor(Index), new OptionBuilder(new Random(seed)), Microsoft.Extensions.Options.Options.Create(Options), new Random(seed))
            .Generate(mode);
        var setup = new MatchSetup(
            MatchId: 7,
            mode,
            new MatchPlayer(UserX, "xavier", Mark.X, ParticipantId: 1001, RatingBefore: 800),
            new MatchPlayer(UserO, "olivia", Mark.O, ParticipantId: 2002, RatingBefore: 900),
            Grid,
            Enumerable.Range(5000, 9).ToList(),
            Index);
        Engine = new MatchEngine(setup, Options, new AnswerValidator(new ExactMatcher(), Microsoft.Extensions.Options.Options.Create(Options)), new Random(seed));
    }

    public GameOptions Options { get; }

    public PlayerIndex Index { get; }

    public GeneratedGrid Grid { get; }

    public MatchEngine Engine { get; }

    public DateTimeOffset Now { get; set; } = new(2026, 11, 1, 12, 0, 0, TimeSpan.Zero);

    public List<(int UserId, string Name, object?[] Args)> Sent { get; } = [];

    public MatchOutcome? Outcome { get; private set; }

    public void Start() => Apply(Engine.Start(Now));

    public void Handle(MatchInput input) => Apply(Engine.Handle(input, Now));

    /// <summary>Moves time to the latest pending timer of <paramref name="kind"/> and delivers it.</summary>
    public void Fire(TimerKind kind, int? userId = null)
    {
        var timer = timers.Last(t => t.Input.Kind == kind && (userId is null || t.Input.UserId == userId));
        timers.Remove(timer);
        if (timer.Due > Now)
        {
            Now = timer.Due;
        }

        Handle(timer.Input);
    }

    public bool HasTimer(TimerKind kind) => timers.Any(t => t.Input.Kind == kind);

    /// <summary>Start, countdown and coin flip: returns the first picker.</summary>
    public int ToPicking()
    {
        Start();
        Fire(TimerKind.Countdown);
        Fire(TimerKind.CoinFlip);
        return Picker;
    }

    public int Picker => (int)Last(UserX, nameof(IMatchClient.PickRequested))[0]!;

    public int NextSeq => (int)Last(UserX, nameof(IMatchClient.PickRequested))[1]!;

    public int OpenSeq => ((QuestionDto)Last(UserX, nameof(IMatchClient.QuestionOpened))[0]!).QuestionSeq;

    public static int Other(int userId) => userId == UserX ? UserO : UserX;

    public void Pick(int userId, int row, int col) => Handle(new PickCellInput(userId, NextSeq, row, col));

    public void Answer(int userId, string? answer, int? seq = null) => Handle(new SubmitAnswerInput(userId, seq ?? OpenSeq, answer));

    public string CorrectKey(int row, int col) => Grid[row, col].Options.Single(o => o.IsCorrect).Key.ToString();

    public string WrongKey(int row, int col) => Grid[row, col].Options.First(o => !o.IsCorrect).Key.ToString();

    /// <summary>Hard mode: a player who played for both franchises of the cell.</summary>
    public string ValidName(int row, int col)
    {
        var cell = Grid[row, col];
        return Index.GetPlayer(Index.GetPair(cell.RowTeamId, cell.ColumnTeamId)!.PlayerIds[0])!.FullName;
    }

    /// <summary>Picks and answers correctly; the picker must be <paramref name="userId"/>.</summary>
    public void Claim(int userId, int row, int col)
    {
        Pick(userId, row, col);
        Answer(userId, Engine.Setup.Mode == DifficultyMode.Hard ? ValidName(row, col) : CorrectKey(row, col));
    }

    public List<object?[]> Messages(int userId, string name) =>
        Sent.Where(s => s.UserId == userId && s.Name == name).Select(s => s.Args).ToList();

    public object?[] Last(int userId, string name) => Messages(userId, name).Last();

    public string? LastRejection(int userId) => Messages(userId, nameof(IMatchClient.AnswerRejected)).LastOrDefault()?[0] as string;

    private void Apply(EngineOutput output)
    {
        foreach (var message in output.Messages)
        {
            message.Send(new RecordingClient(this, message.UserId)).GetAwaiter().GetResult();
        }

        foreach (var timer in output.Timers)
        {
            timers.Add((Now + timer.Delay, timer.Input));
        }

        Outcome ??= output.Outcome;
    }

    private sealed class ExactMatcher : INameMatcher
    {
        public int Score(string normalizedQuery, string normalizedName) => normalizedQuery == normalizedName ? 100 : 0;
    }

    private sealed class RecordingClient(EngineHarness harness, int userId) : IMatchClient
    {
        public Task QueueStatus(int waitSeconds) => Record(nameof(QueueStatus), waitSeconds);

        public Task MatchFound(MatchStateDto state) => Record(nameof(MatchFound), state);

        public Task CoinFlip(int firstPickerUserId) => Record(nameof(CoinFlip), firstPickerUserId);

        public Task PickRequested(int pickerUserId, int questionSeq, DateTimeOffset deadline) =>
            Record(nameof(PickRequested), pickerUserId, questionSeq, deadline);

        public Task QuestionOpened(QuestionDto question) => Record(nameof(QuestionOpened), question);

        public Task AnswerRejected(string reason) => Record(nameof(AnswerRejected), reason);

        public Task PenaltyStarted(DateTimeOffset until) => Record(nameof(PenaltyStarted), until);

        public Task PlayersUnlocked() => Record(nameof(PlayersUnlocked));

        public Task CellClaimed(CellResultDto result) => Record(nameof(CellClaimed), result);

        public Task CellNeutral(CellResultDto result) => Record(nameof(CellNeutral), result);

        public Task OpponentDisconnected(int graceSeconds) => Record(nameof(OpponentDisconnected), graceSeconds);

        public Task OpponentReconnected() => Record(nameof(OpponentReconnected));

        public Task StateSync(MatchStateDto state) => Record(nameof(StateSync), state);

        public Task MatchFinished(MatchFinishedDto result) => Record(nameof(MatchFinished), result);

        private Task Record(string name, params object?[] args)
        {
            harness.Sent.Add((userId, name, args));
            return Task.CompletedTask;
        }
    }
}
