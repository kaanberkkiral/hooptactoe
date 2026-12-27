using HoopTacToe.Application.Game;
using HoopTacToe.Domain.Enums;
using HoopTacToe.Domain.Rules;

namespace HoopTacToe.Application.Matches;

/// <summary>A message for one user; <paramref name="Name"/> is the <see cref="IMatchClient"/> method (for logs and tests).</summary>
public sealed record OutgoingMessage(int UserId, string Name, Func<IMatchClient, Task> Send);

public sealed record TimerRequest(TimeSpan Delay, TimerInput Input);

/// <summary>What one input caused: messages in send order, timers to start, and the outcome once the match ended.</summary>
public sealed class EngineOutput
{
    public List<OutgoingMessage> Messages { get; } = [];

    public List<TimerRequest> Timers { get; } = [];

    public MatchOutcome? Outcome { get; set; }
}

/// <summary>
/// The rules of one running match as a pure state machine (PROJECT.md §2–3, SDD Table 6). It has no threads, timers
/// or I/O: <see cref="MatchSession"/> feeds it one input at a time in server receive order and carries out the
/// returned messages and timers. Timers carry a token, so a timer that fires after its phase is over is ignored.
/// </summary>
internal sealed class MatchEngine
{
    private const int MaxAnswerLength = 128; // AnswerAttempts.SubmittedText

    private readonly MatchSetup setup;
    private readonly GameOptions options;
    private readonly IAnswerValidator validator;
    private readonly Random random;

    private readonly PlayerState[] players;
    private readonly CellState[] states = Enumerable.Repeat(CellState.Unopened, BoardLines.CellCount).ToArray();
    private readonly Mark?[] claimedBy = new Mark?[BoardLines.CellCount];
    private readonly Mark?[] pickedBy = new Mark?[BoardLines.CellCount];
    private readonly byte?[] openOrder = new byte?[BoardLines.CellCount];
    private readonly DateTimeOffset?[] openedAt = new DateTimeOffset?[BoardLines.CellCount];
    private readonly DateTimeOffset?[] resolvedAt = new DateTimeOffset?[BoardLines.CellCount];
    private readonly string?[] answers = new string?[BoardLines.CellCount];
    // Part of the photo URLs: match ids start again after a database restore, and browsers cache the photos,
    // so the same /api/match-photos/{id}/… address must not show an older match's player. Random, so it says
    // nothing about the answer.
    private readonly string photoKey = Guid.NewGuid().ToString("N")[..12];
    private readonly List<AttemptRecord> attempts = [];

    private EngineOutput output = new();
    private Mark picker = Mark.X;
    private Mark? firstPicker;
    private int questionSeq;
    private int pickTurn;
    private int? openCell;
    private DateTimeOffset? phaseDeadline;

    public MatchEngine(MatchSetup setup, GameOptions options, IAnswerValidator validator, Random random)
    {
        this.setup = setup;
        this.options = options;
        this.validator = validator;
        this.random = random;
        players = [new PlayerState(setup.X), new PlayerState(setup.O)];
    }

    public MatchPhase Phase { get; private set; } = MatchPhase.Countdown;

    public MatchSetup Setup => setup;

    /// <summary>Sends MatchFound to both players and starts the countdown.</summary>
    public EngineOutput Start(DateTimeOffset now)
    {
        output = new EngineOutput();
        phaseDeadline = now.AddSeconds(options.CountdownSeconds);
        foreach (var player in players)
        {
            var state = StateFor(player, now);
            Send(player, nameof(IMatchClient.MatchFound), c => c.MatchFound(state));
        }

        output.Timers.Add(new TimerRequest(TimeSpan.FromSeconds(options.CountdownSeconds), new TimerInput(TimerKind.Countdown, 0)));
        return output;
    }

    public EngineOutput Handle(MatchInput input, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(input);
        output = new EngineOutput();

        if (Phase == MatchPhase.Finished)
        {
            if (input is RejoinInput rejoin && Find(rejoin.UserId) is { } finishedPlayer)
            {
                var state = StateFor(finishedPlayer, now);
                Send(finishedPlayer, nameof(IMatchClient.StateSync), c => c.StateSync(state));
            }

            return output;
        }

        switch (input)
        {
            case PickCellInput pick when Find(pick.UserId) is { } player:
                OnPick(player, pick, now);
                break;
            case SubmitAnswerInput answer when Find(answer.UserId) is { } player:
                OnAnswer(player, answer, now);
                break;
            case LeaveInput leave when Find(leave.UserId) is { } player:
                Finish(MatchStatus.Finished, EndReason.Forfeit, Opponent(player).Mark, null, now);
                break;
            case DisconnectedInput disconnected when Find(disconnected.UserId) is { } player:
                OnDisconnected(player);
                break;
            case RejoinInput rejoin when Find(rejoin.UserId) is { } player:
                OnRejoin(player, now);
                break;
            case TimerInput timer:
                OnTimer(timer, now);
                break;
            case ServerShutdownInput:
                Finish(MatchStatus.Cancelled, EndReason.Cancelled, null, null, now);
                break;
        }

        return output;
    }

    private void OnTimer(TimerInput timer, DateTimeOffset now)
    {
        switch (timer.Kind)
        {
            case TimerKind.Countdown when Phase == MatchPhase.Countdown:
                picker = random.Next(2) == 0 ? Mark.X : Mark.O;
                firstPicker = picker;
                Phase = MatchPhase.CoinFlip;
                phaseDeadline = now.AddSeconds(options.CoinFlipSeconds);
                var firstPickerUserId = Player(picker).Info.UserId;
                SendBoth(nameof(IMatchClient.CoinFlip), c => c.CoinFlip(firstPickerUserId));
                output.Timers.Add(new TimerRequest(TimeSpan.FromSeconds(options.CoinFlipSeconds), new TimerInput(TimerKind.CoinFlip, 0)));
                break;

            case TimerKind.CoinFlip when Phase == MatchPhase.CoinFlip:
                BeginPicking(now, players);
                break;

            case TimerKind.PickDeadline when Phase == MatchPhase.Picking && timer.Token == pickTurn:
                var unopened = Enumerable.Range(0, BoardLines.CellCount).Where(i => states[i] == CellState.Unopened).ToArray();
                OpenQuestion(unopened[random.Next(unopened.Length)], now);
                break;

            case TimerKind.QuestionDeadline when Phase == MatchPhase.QuestionOpen && timer.Token == questionSeq:
                ResolveNeutral(openCell!.Value, now);
                break;

            case TimerKind.ReconnectGrace when timer.UserId is { } userId && Find(userId) is { Connected: false } gone && timer.Token == gone.GraceToken:
                if (Opponent(gone).Connected)
                {
                    Finish(MatchStatus.Finished, EndReason.Forfeit, Opponent(gone).Mark, null, now);
                }
                else
                {
                    Finish(MatchStatus.Abandoned, null, null, null, now);
                }

                break;
        }
    }

    /// <summary>Asks the picker for a cell; while a player is disconnected the match waits instead (no new questions).</summary>
    private void BeginPicking(DateTimeOffset now, IEnumerable<PlayerState> recipients)
    {
        if (players.Any(p => !p.Connected))
        {
            Phase = MatchPhase.WaitingForReconnect;
            phaseDeadline = null;
            return;
        }

        Phase = MatchPhase.Picking;
        pickTurn++;
        phaseDeadline = now.AddSeconds(options.PickSeconds);

        var (pickerUserId, seq, deadline) = (Player(picker).Info.UserId, questionSeq + 1, phaseDeadline.Value);
        foreach (var player in recipients)
        {
            Send(player, nameof(IMatchClient.PickRequested), c => c.PickRequested(pickerUserId, seq, deadline));
        }

        output.Timers.Add(new TimerRequest(TimeSpan.FromSeconds(options.PickSeconds), new TimerInput(TimerKind.PickDeadline, pickTurn)));
    }

    private void OnPick(PlayerState player, PickCellInput pick, DateTimeOffset now)
    {
        // Only the current picker, for the announced question, an unopened cell; anything else is ignored (SDD).
        if (Phase != MatchPhase.Picking || player.Mark != picker || pick.QuestionSeq != questionSeq + 1
            || pick.Row is < 0 or >= BoardLines.Size || pick.Col is < 0 or >= BoardLines.Size)
        {
            return;
        }

        var index = BoardLines.IndexOf(pick.Row, pick.Col);
        if (states[index] == CellState.Unopened)
        {
            OpenQuestion(index, now);
        }
    }

    private void OpenQuestion(int index, DateTimeOffset now)
    {
        questionSeq++;
        openCell = index;
        states[index] = CellState.Open;
        pickedBy[index] = picker;
        openOrder[index] = (byte)questionSeq;
        openedAt[index] = now;
        foreach (var player in players)
        {
            player.Locked = false;
            player.PenaltyUntil = null;
        }

        Phase = MatchPhase.QuestionOpen;
        phaseDeadline = now.AddSeconds(options.For(setup.Mode).AnswerSeconds);

        var question = Question(index);
        SendBoth(nameof(IMatchClient.QuestionOpened), c => c.QuestionOpened(question));
        output.Timers.Add(new TimerRequest(
            TimeSpan.FromSeconds(options.For(setup.Mode).AnswerSeconds),
            new TimerInput(TimerKind.QuestionDeadline, questionSeq)));
    }

    private void OnAnswer(PlayerState player, SubmitAnswerInput answer, DateTimeOffset now)
    {
        if (answer.QuestionSeq < 1 || answer.QuestionSeq > questionSeq)
        {
            return; // not opened yet or invalid: ignored
        }

        var hard = setup.Mode == DifficultyMode.Hard;
        var text = hard ? Truncate(answer.Answer) : null;
        if (!hard && answer.Answer is not { Length: 1 })
        {
            return; // malformed option key
        }

        if (answer.QuestionSeq != questionSeq || Phase != MatchPhase.QuestionOpen)
        {
            // The question was already resolved (other player first, or the deadline): "too late".
            var lateCell = Array.IndexOf(openOrder, (byte)answer.QuestionSeq);
            attempts.Add(new AttemptRecord(setup.CellIds[lateCell], player.Info.ParticipantId, null, text, now, AttemptOutcome.Late));
            Reject(player, AnswerRejections.Late);
            return;
        }

        if (player.Locked)
        {
            Reject(player, AnswerRejections.Locked);
            return;
        }

        if (player.PenaltyUntil > now)
        {
            Reject(player, AnswerRejections.Penalty);
            return;
        }

        var index = openCell!.Value;
        var cell = setup.Grid.Cells[index];
        var check = hard
            ? validator.ValidateText(setup.Index, cell, text ?? string.Empty)
            : validator.ValidateOption(cell, answer.Answer![0]);
        attempts.Add(new AttemptRecord(setup.CellIds[index], player.Info.ParticipantId, check.PlayerId, text, now, check.Outcome));

        switch (check.Outcome)
        {
            case AttemptOutcome.Correct:
                ResolveClaimed(index, player, check.PlayerId, now);
                break;

            case AttemptOutcome.Ambiguous:
                Reject(player, AnswerRejections.Ambiguous); // no penalty
                break;

            case AttemptOutcome.Wrong when hard:
                Reject(player, AnswerRejections.Wrong);
                var until = now.AddSeconds(options.HardPenaltySeconds);
                player.PenaltyUntil = until;
                Send(player, nameof(IMatchClient.PenaltyStarted), c => c.PenaltyStarted(until));
                break;

            case AttemptOutcome.Wrong:
                Reject(player, AnswerRejections.Wrong);
                player.Locked = true;
                if (players.All(p => p.Locked))
                {
                    foreach (var p in players)
                    {
                        p.Locked = false;
                    }

                    SendBoth(nameof(IMatchClient.PlayersUnlocked), c => c.PlayersUnlocked());
                }

                break;
        }
    }

    private void ResolveClaimed(int index, PlayerState player, int? answerPlayerId, DateTimeOffset now)
    {
        states[index] = CellState.Claimed;
        claimedBy[index] = player.Mark;
        resolvedAt[index] = now;

        var answer = answerPlayerId is { } id ? setup.Index.GetPlayer(id)?.FullName : null;
        answers[index] = answer;
        var result = new CellResultDto(index / BoardLines.Size, index % BoardLines.Size, player.Mark, player.Info.UserName, answer, Photo(index));
        SendBoth(nameof(IMatchClient.CellClaimed), c => c.CellClaimed(result));

        picker = player.Mark; // the claimer picks next
        AfterResolution(now);
    }

    private void ResolveNeutral(int index, DateTimeOffset now)
    {
        states[index] = CellState.Neutral;
        resolvedAt[index] = now;

        // Hard mode has many valid answers, so only Easy/Medium reveal the target.
        var target = setup.Grid.Cells[index].TargetPlayerId is { } id ? setup.Index.GetPlayer(id)?.FullName : null;
        answers[index] = target;
        var result = new CellResultDto(index / BoardLines.Size, index % BoardLines.Size, null, null, target, Photo(index));
        SendBoth(nameof(IMatchClient.CellNeutral), c => c.CellNeutral(result));

        picker = Opposite(pickedBy[index]!.Value); // the player who did not pick this cell picks next
        AfterResolution(now);
    }

    /// <summary>Win check (8 lines), then a full board, then early draw (PROJECT.md §3.6).</summary>
    private void AfterResolution(DateTimeOffset now)
    {
        openCell = null;
        var board = Board();
        foreach (var mark in new[] { Mark.X, Mark.O })
        {
            if (BoardLines.All.FirstOrDefault(line => line.All(i => board[i].ClaimedBy == mark)) is { } line)
            {
                var winningLine = line.Select(i => new CellRefDto(i / BoardLines.Size, i % BoardLines.Size)).ToList();
                Finish(MatchStatus.Finished, EndReason.Line, mark, winningLine, now);
                return;
            }
        }

        if (board.All(c => !c.IsUnresolved))
        {
            Finish(MatchStatus.Finished, EndReason.Draw, null, null, now);
        }
        else if (BoardLines.IsEarlyDraw(board))
        {
            Finish(MatchStatus.Finished, EndReason.EarlyDraw, null, null, now);
        }
        else
        {
            BeginPicking(now, players);
        }
    }

    private void OnDisconnected(PlayerState player)
    {
        if (!player.Connected)
        {
            return;
        }

        player.Connected = false;
        player.GraceToken++;
        var grace = options.ReconnectGraceSeconds;
        Send(Opponent(player), nameof(IMatchClient.OpponentDisconnected), c => c.OpponentDisconnected(grace));
        output.Timers.Add(new TimerRequest(
            TimeSpan.FromSeconds(grace),
            new TimerInput(TimerKind.ReconnectGrace, player.GraceToken, player.Info.UserId)));

        // An open question runs to its deadline; a pending pick waits until the player is back.
        if (Phase == MatchPhase.Picking)
        {
            Phase = MatchPhase.WaitingForReconnect;
            phaseDeadline = null;
        }
    }

    private void OnRejoin(PlayerState player, DateTimeOffset now)
    {
        var wasDisconnected = !player.Connected;
        player.Connected = true;
        player.GraceToken++; // stops the grace timer

        if (Phase == MatchPhase.WaitingForReconnect && players.All(p => p.Connected))
        {
            BeginPicking(now, [Opponent(player)]); // the rejoining player learns about the pick from StateSync
        }

        var state = StateFor(player, now);
        Send(player, nameof(IMatchClient.StateSync), c => c.StateSync(state));
        if (wasDisconnected)
        {
            Send(Opponent(player), nameof(IMatchClient.OpponentReconnected), c => c.OpponentReconnected());
        }
    }

    private void Finish(MatchStatus status, EndReason? reason, Mark? winner, IReadOnlyList<CellRefDto>? line, DateTimeOffset now)
    {
        Phase = MatchPhase.Finished;
        phaseDeadline = null;
        openCell = null;

        var cells = Enumerable.Range(0, BoardLines.CellCount)
            .Select(i => new CellOutcome(
                i / BoardLines.Size,
                i % BoardLines.Size,
                states[i],
                ParticipantId(pickedBy[i]),
                ParticipantId(claimedBy[i]),
                openOrder[i],
                openedAt[i],
                resolvedAt[i]))
            .ToList();

        output.Outcome = new MatchOutcome(status, reason, winner, line, ParticipantId(firstPicker), cells, attempts.ToList(), now);
    }

    private MatchStateDto StateFor(PlayerState player, DateTimeOffset now)
    {
        var teams = setup.Index.Teams.ToDictionary(t => t.Id);
        TeamDto Team(int id) => new(id, teams[id].Code, teams[id].Name);

        return new MatchStateDto(
            setup.MatchId,
            setup.Mode,
            Phase,
            player.Mark,
            players.Select(p => new MatchPlayerDto(p.Info.UserId, p.Info.UserName, p.Mark, p.Info.RatingBefore, p.Connected)).ToList(),
            setup.Grid.RowTeamIds.Select(Team).ToList(),
            setup.Grid.ColumnTeamIds.Select(Team).ToList(),
            Enumerable.Range(0, BoardLines.CellCount)
                .Select(i => new BoardCellDto(i / BoardLines.Size, i % BoardLines.Size, states[i], claimedBy[i], Photo(i), answers[i]))
                .ToList(),
            firstPicker is null ? null : Player(picker).Info.UserId,
            questionSeq + 1,
            phaseDeadline,
            openCell is { } open ? Question(open) : null,
            player.Locked,
            player.PenaltyUntil > now ? player.PenaltyUntil : null,
            new MatchTimingsDto(
                options.CountdownSeconds, options.CoinFlipSeconds, options.PickSeconds,
                options.For(setup.Mode).AnswerSeconds, options.HardPenaltySeconds, options.ReconnectGraceSeconds));
    }

    private QuestionDto Question(int index)
    {
        var cell = setup.Grid.Cells[index];
        var optionDtos = cell.Options.Select(o => new OptionDto(o.Key, setup.Index.GetPlayer(o.PlayerId)!.FullName)).ToList();
        return new QuestionDto(openOrder[index]!.Value, cell.Row, cell.Col, optionDtos, phaseDeadline!.Value);
    }

    /// <summary>Easy mode: the target's photo on the grid cell, through the server's photo proxy.</summary>
    private PhotoDto? Photo(int index)
    {
        if (setup.Mode != DifficultyMode.Easy || setup.Grid.Cells[index].TargetPlayerId is not { } targetId
            || setup.Index.GetPlayer(targetId) is not { PhotoUrl: not null } target)
        {
            return null;
        }

        var url = $"/api/match-photos/{setup.MatchId}/{index / BoardLines.Size}/{index % BoardLines.Size}?k={photoKey}";
        var credit = target.PhotoCredit;
        var resolved = states[index] is CellState.Claimed or CellState.Neutral;
        return new PhotoDto(url, credit?.Author, credit?.License, credit?.LicenseUrl, resolved ? credit?.SourceUrl : null);
    }

    /// <summary>The real photo address of a cell, for the proxy only (never sent to clients).</summary>
    public string? PhotoSource(int row, int col) =>
        setup.Mode == DifficultyMode.Easy && setup.Grid[row, col].TargetPlayerId is { } targetId
            ? setup.Index.GetPlayer(targetId)?.PhotoUrl
            : null;

    private BoardCell[] Board() =>
        Enumerable.Range(0, BoardLines.CellCount).Select(i => new BoardCell(states[i], claimedBy[i])).ToArray();

    private void Reject(PlayerState player, string reason) =>
        Send(player, nameof(IMatchClient.AnswerRejected), c => c.AnswerRejected(reason));

    private void Send(PlayerState player, string name, Func<IMatchClient, Task> send) =>
        output.Messages.Add(new OutgoingMessage(player.Info.UserId, name, send));

    private void SendBoth(string name, Func<IMatchClient, Task> send)
    {
        foreach (var player in players)
        {
            Send(player, name, send);
        }
    }

    private PlayerState? Find(int userId) => players.FirstOrDefault(p => p.Info.UserId == userId);

    private PlayerState Player(Mark mark) => mark == Mark.X ? players[0] : players[1];

    private PlayerState Opponent(PlayerState player) => player == players[0] ? players[1] : players[0];

    private int? ParticipantId(Mark? mark) => mark is { } m ? Player(m).Info.ParticipantId : null;

    private static Mark Opposite(Mark mark) => mark == Mark.X ? Mark.O : Mark.X;

    /// <summary>Typed answers are stored trimmed and cut to the database column length.</summary>
    private static string? Truncate(string? text)
    {
        var trimmed = text?.Trim();
        return trimmed is { Length: > MaxAnswerLength } ? trimmed[..MaxAnswerLength] : trimmed;
    }

    private sealed class PlayerState(MatchPlayer info)
    {
        public MatchPlayer Info { get; } = info;

        public Mark Mark => Info.Mark;

        public bool Connected { get; set; } = true;

        public int GraceToken { get; set; }

        /// <summary>Easy/Medium: answered the open question wrong.</summary>
        public bool Locked { get; set; }

        /// <summary>Hard: cannot submit before this time.</summary>
        public DateTimeOffset? PenaltyUntil { get; set; }
    }
}
