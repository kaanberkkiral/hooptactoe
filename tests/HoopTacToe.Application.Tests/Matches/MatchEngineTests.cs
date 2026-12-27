using HoopTacToe.Application.Matches;
using HoopTacToe.Domain.Enums;
using static HoopTacToe.Application.Tests.Matches.EngineHarness;

namespace HoopTacToe.Application.Tests.Matches;

[Trait("Category", "NFR-R1")]
[Trait("Category", "NFR-S4")]
public class MatchEngineTests
{
    [Fact]
    public void Start_SendsMatchFound_ThenCoinFlip_ThenPickRequested()
    {
        var h = new EngineHarness(DifficultyMode.Medium);

        h.Start();
        var found = (MatchStateDto)h.Last(UserO, nameof(IMatchClient.MatchFound))[0]!;
        Assert.Equal((MatchPhase.Countdown, Mark.O, 9, 3), (found.Phase, found.You, found.Cells.Count, found.Rows.Count));
        Assert.Equal(h.Now.AddSeconds(5), found.PhaseDeadline);
        Assert.Empty(h.Messages(UserX, nameof(IMatchClient.CoinFlip)));

        h.Fire(TimerKind.Countdown);
        var firstPicker = (int)h.Last(UserX, nameof(IMatchClient.CoinFlip))[0]!;
        Assert.Empty(h.Messages(UserX, nameof(IMatchClient.PickRequested))); // the coin animation plays first

        h.Fire(TimerKind.CoinFlip);
        Assert.Equal(firstPicker, h.Picker);
        Assert.Equal(1, h.NextSeq);
        Assert.Single(h.Messages(UserO, nameof(IMatchClient.PickRequested)));
    }

    [Fact]
    public void Easy_ShowsEveryTargetPhotoOnTheGrid_AndTheQuestionOnlyNames()
    {
        var easy = new EngineHarness(DifficultyMode.Easy);
        easy.Start();
        var found = (MatchStateDto)easy.Last(UserX, nameof(IMatchClient.MatchFound))[0]!;
        Assert.All(found.Cells, c => Assert.Matches($"^/api/match-photos/7/{c.Row}/{c.Col}\\?k=[0-9a-f]{{12}}$", c.Photo!.Url)); // the real address stays on the server
        Assert.Single(found.Cells.Select(c => c.Photo!.Url.Split("?k=")[1]).Distinct()); // one key per match
        Assert.All(found.Cells, c => Assert.Null(c.Answer)); // names stay hidden
        Assert.Equal(easy.Index.GetPlayer(easy.Grid[2, 1].TargetPlayerId!.Value)!.PhotoUrl, easy.Engine.PhotoSource(2, 1));

        easy.Fire(TimerKind.Countdown);
        easy.Fire(TimerKind.CoinFlip);
        easy.Pick(easy.Picker, 1, 1);
        var question = (QuestionDto)easy.Last(UserO, nameof(IMatchClient.QuestionOpened))[0]!;
        Assert.Equal((1, 1, 1, 4), (question.QuestionSeq, question.Row, question.Col, question.Options.Count));
        Assert.Equal("ABCD", string.Concat(question.Options.Select(o => o.Key)));
        Assert.Equal(easy.Now.AddSeconds(10), question.Deadline);

        var medium = new EngineHarness(DifficultyMode.Medium);
        medium.Start();
        Assert.All(((MatchStateDto)medium.Last(UserX, nameof(IMatchClient.MatchFound))[0]!).Cells, c => Assert.Null(c.Photo));
    }

    [Fact]
    public void CommonsSourceLink_WhichNamesThePlayer_ComesOnlyWithTheResolution()
    {
        var h = new EngineHarness(DifficultyMode.Easy);
        var picker = h.ToPicking();
        var before = ((MatchStateDto)h.Last(UserX, nameof(IMatchClient.MatchFound))[0]!).Cells[0].Photo!;
        Assert.Equal(("CC BY 2.0", null), (before.License, before.SourceUrl));
        Assert.NotNull(before.Author);

        h.Claim(picker, 0, 0);

        var claimed = (CellResultDto)h.Last(UserO, nameof(IMatchClient.CellClaimed))[0]!;
        Assert.StartsWith("https://commons.example.test/File:", claimed.Photo!.SourceUrl, StringComparison.Ordinal);
    }

    [Fact]
    public void StateSync_ShowsTheNamesOfResolvedCells()
    {
        var h = new EngineHarness(DifficultyMode.Easy);
        var picker = h.ToPicking();
        h.Claim(picker, 0, 0);

        h.Handle(new RejoinInput(picker));

        var cell = ((MatchStateDto)h.Last(picker, nameof(IMatchClient.StateSync))[0]!).Cells[0];
        Assert.Equal(h.Index.GetPlayer(h.Grid[0, 0].TargetPlayerId!.Value)!.FullName, cell.Answer);
    }

    [Fact]
    public void OnlyThePicker_CanOpenAnUnopenedCell_ForTheAnnouncedQuestion()
    {
        var h = new EngineHarness(DifficultyMode.Medium);
        var picker = h.ToPicking();

        h.Pick(Other(picker), 0, 0); // not the picker
        h.Handle(new PickCellInput(picker, QuestionSeq: 5, 0, 0)); // wrong question number
        h.Handle(new PickCellInput(picker, h.NextSeq, 3, 0)); // off the board
        Assert.Empty(h.Messages(UserX, nameof(IMatchClient.QuestionOpened)));

        h.Pick(picker, 0, 0);
        h.Pick(picker, 0, 1); // a question is already open
        Assert.Single(h.Messages(UserX, nameof(IMatchClient.QuestionOpened)));
    }

    [Fact]
    public void PickDeadline_OpensARandomUnopenedCell()
    {
        var h = new EngineHarness(DifficultyMode.Medium);
        h.ToPicking();

        h.Fire(TimerKind.PickDeadline);

        var question = (QuestionDto)h.Last(UserX, nameof(IMatchClient.QuestionOpened))[0]!;
        Assert.Equal(1, question.QuestionSeq);
    }

    [Fact]
    public void FirstCorrectAnswer_ClaimsTheCell_AndTheSecondIsLate()
    {
        var h = new EngineHarness(DifficultyMode.Medium);
        var picker = h.ToPicking();
        var other = Other(picker);
        h.Pick(picker, 2, 2);

        h.Answer(other, h.CorrectKey(2, 2)); // the non-picker is faster
        h.Answer(picker, h.CorrectKey(2, 2));

        var claimed = (CellResultDto)h.Last(picker, nameof(IMatchClient.CellClaimed))[0]!;
        Assert.Equal((2, 2), (claimed.Row, claimed.Col));
        Assert.Equal(other == UserX ? Mark.X : Mark.O, claimed.Mark);
        Assert.Equal(h.Index.GetPlayer(h.Grid[2, 2].TargetPlayerId!.Value)!.FullName, claimed.Answer);
        Assert.Equal(AnswerRejections.Late, h.LastRejection(picker));
        Assert.Equal(other, h.Picker); // the claimer picks next

        h.Fire(TimerKind.PickDeadline); // advance to finish with a forfeit and look at the attempts
        h.Handle(new LeaveInput(picker));
        Assert.Equal([AttemptOutcome.Correct, AttemptOutcome.Late], h.Outcome!.Attempts.Select(a => a.Outcome));
        Assert.Equal(5008, h.Outcome.Attempts[0].CellId); // cell ids are row by row
    }

    [Fact]
    public void Deadline_MakesTheCellNeutral_AndTheOtherPlayerPicksNext()
    {
        var h = new EngineHarness(DifficultyMode.Medium);
        var picker = h.ToPicking();
        h.Pick(picker, 0, 0);
        var seq = h.OpenSeq;

        h.Fire(TimerKind.QuestionDeadline);
        h.Answer(picker, h.CorrectKey(0, 0), seq);

        var neutral = (CellResultDto)h.Last(UserX, nameof(IMatchClient.CellNeutral))[0]!;
        Assert.Equal(h.Index.GetPlayer(h.Grid[0, 0].TargetPlayerId!.Value)!.FullName, neutral.Answer); // revealed after the deadline
        Assert.Empty(h.Messages(UserX, nameof(IMatchClient.CellClaimed)));
        Assert.Equal(AnswerRejections.Late, h.LastRejection(picker));
        Assert.Equal(Other(picker), h.Picker);
        Assert.Equal(2, h.NextSeq);
    }

    [Fact]
    public void WrongAnswer_LocksThePlayer_UntilBothAreWrong()
    {
        var h = new EngineHarness(DifficultyMode.Easy);
        var picker = h.ToPicking();
        var other = Other(picker);
        h.Pick(picker, 1, 0);

        h.Answer(picker, h.WrongKey(1, 0));
        h.Answer(picker, h.CorrectKey(1, 0));
        Assert.Equal(AnswerRejections.Locked, h.LastRejection(picker));

        h.Answer(other, h.WrongKey(1, 0));
        Assert.Single(h.Messages(picker, nameof(IMatchClient.PlayersUnlocked)));

        h.Answer(picker, h.CorrectKey(1, 0)); // unlocked: may try again
        Assert.Single(h.Messages(other, nameof(IMatchClient.CellClaimed)));
    }

    [Fact]
    public void Hard_WrongAnswerStartsAPenalty_AmbiguousDoesNot()
    {
        var h = new EngineHarness(DifficultyMode.Hard);
        var picker = h.ToPicking();
        h.Pick(picker, 0, 1);

        h.Answer(picker, "Nobody Atall");
        Assert.Equal(AnswerRejections.Wrong, h.LastRejection(picker));
        var until = (DateTimeOffset)h.Last(picker, nameof(IMatchClient.PenaltyStarted))[0]!;
        Assert.Equal(h.Now.AddSeconds(2), until);

        h.Answer(picker, h.ValidName(0, 1));
        Assert.Equal(AnswerRejections.Penalty, h.LastRejection(picker));

        h.Now = until;
        h.Answer(picker, "Pair"); // part of many names: ambiguous, no new penalty
        Assert.Equal(AnswerRejections.Ambiguous, h.LastRejection(picker));
        Assert.Single(h.Messages(picker, nameof(IMatchClient.PenaltyStarted)));

        h.Answer(picker, h.ValidName(0, 1));
        Assert.Single(h.Messages(picker, nameof(IMatchClient.CellClaimed)));
    }

    [Fact]
    public void CompletingALine_WinsTheMatch()
    {
        var h = new EngineHarness(DifficultyMode.Medium);
        var picker = h.ToPicking();

        h.Claim(picker, 0, 0);
        h.Claim(picker, 1, 1);
        h.Claim(picker, 2, 2);

        var outcome = h.Outcome!;
        Assert.Equal((MatchStatus.Finished, EndReason.Line), (outcome.Status, outcome.EndReason));
        Assert.Equal(picker == UserX ? Mark.X : Mark.O, outcome.Winner);
        Assert.Equal([(0, 0), (1, 1), (2, 2)], outcome.WinningLine!.Select(c => (c.Row, c.Col)));
        Assert.Equal(MatchResult.Win, outcome.ResultFor(outcome.Winner!.Value));
        Assert.Equal(3, outcome.Cells.Count(c => c.State == CellState.Claimed));
        Assert.Equal(picker == UserX ? 1001 : 2002, outcome.FirstPickerParticipantId);
        Assert.Equal(MatchPhase.Finished, h.Engine.Phase);
    }

    [Fact]
    public void EarlyDraw_EndsTheMatchBeforeTheBoardIsFull()
    {
        var h = new EngineHarness(DifficultyMode.Medium);
        var f = h.ToPicking();
        var s = Other(f);

        h.Claim(f, 0, 0);
        h.Pick(f, 1, 1);
        h.Answer(s, h.CorrectKey(1, 1));
        h.Pick(s, 2, 2);
        h.Answer(f, h.CorrectKey(2, 2));
        h.Pick(f, 0, 2);
        h.Answer(s, h.CorrectKey(0, 2));
        h.Pick(s, 2, 0);
        h.Answer(f, h.CorrectKey(2, 0));
        // F . S
        // . S .     F can still win column 0 or row 2, S row 1 or column 1.
        // F . F
        h.Pick(f, 2, 1);
        h.Fire(TimerKind.QuestionDeadline); // neutral blocks row 2 and column 1
        Assert.Null(h.Outcome);

        h.Pick(s, 1, 0);
        h.Fire(TimerKind.QuestionDeadline); // neutral blocks column 0 and row 1: no line left for anyone

        Assert.Equal(EndReason.EarlyDraw, h.Outcome!.EndReason);
        Assert.Null(h.Outcome.Winner);
        Assert.Equal(2, h.Outcome.Cells.Count(c => c.State == CellState.Unopened));
        Assert.Equal(MatchResult.Draw, h.Outcome.ResultFor(Mark.X));
    }

    [Fact]
    public void Disconnect_PausesNewQuestions_AndRejoinResumes()
    {
        var h = new EngineHarness(DifficultyMode.Medium);
        var picker = h.ToPicking();
        var other = Other(picker);
        h.Pick(picker, 0, 0);

        h.Handle(new DisconnectedInput(other));
        Assert.Equal(30, (int)h.Last(picker, nameof(IMatchClient.OpponentDisconnected))[0]!);

        h.Answer(picker, h.CorrectKey(0, 0)); // the open question goes on
        Assert.Single(h.Messages(picker, nameof(IMatchClient.CellClaimed)));
        Assert.Equal(MatchPhase.WaitingForReconnect, h.Engine.Phase);
        var picks = h.Messages(picker, nameof(IMatchClient.PickRequested)).Count;

        h.Handle(new RejoinInput(other));
        var sync = (MatchStateDto)h.Last(other, nameof(IMatchClient.StateSync))[0]!;
        Assert.Equal((MatchPhase.Picking, picker, 2), (sync.Phase, sync.PickerUserId, sync.NextQuestionSeq));
        Assert.Equal(CellState.Claimed, sync.Cells[0].State);
        Assert.Single(h.Messages(picker, nameof(IMatchClient.OpponentReconnected)));
        Assert.Equal(picks + 1, h.Messages(picker, nameof(IMatchClient.PickRequested)).Count);

        h.Fire(TimerKind.ReconnectGrace); // stale: the player came back
        Assert.Null(h.Outcome);
    }

    [Fact]
    public void Disconnect_DuringPicking_WaitsInsteadOfOpeningARandomCell()
    {
        var h = new EngineHarness(DifficultyMode.Medium);
        var picker = h.ToPicking();

        h.Handle(new DisconnectedInput(picker));
        h.Fire(TimerKind.PickDeadline);

        Assert.Empty(h.Messages(UserX, nameof(IMatchClient.QuestionOpened)));
        Assert.Equal(MatchPhase.WaitingForReconnect, h.Engine.Phase);
    }

    [Fact]
    public void GraceExpiry_IsAForfeit()
    {
        var h = new EngineHarness(DifficultyMode.Medium);
        var picker = h.ToPicking();

        h.Handle(new DisconnectedInput(picker));
        h.Fire(TimerKind.ReconnectGrace);

        Assert.Equal((MatchStatus.Finished, EndReason.Forfeit), (h.Outcome!.Status, h.Outcome.EndReason));
        Assert.Equal(MatchResult.Loss, h.Outcome.ResultFor(picker == UserX ? Mark.X : Mark.O));
    }

    [Fact]
    public void BothGone_AbandonsTheMatchWithoutResults()
    {
        var h = new EngineHarness(DifficultyMode.Medium);
        h.ToPicking();

        h.Handle(new DisconnectedInput(UserX));
        h.Handle(new DisconnectedInput(UserO));
        h.Fire(TimerKind.ReconnectGrace, UserX);

        Assert.Equal(MatchStatus.Abandoned, h.Outcome!.Status);
        Assert.Null(h.Outcome.ResultFor(Mark.X));
        Assert.Null(h.Outcome.ResultFor(Mark.O));
    }

    [Fact]
    public void ServerShutdown_CancelsTheMatchWithoutResults()
    {
        var h = new EngineHarness(DifficultyMode.Medium);
        var picker = h.ToPicking();
        h.Claim(picker, 1, 1);

        h.Handle(new ServerShutdownInput());

        Assert.Equal((MatchStatus.Cancelled, EndReason.Cancelled), (h.Outcome!.Status, h.Outcome.EndReason));
        Assert.Null(h.Outcome.ResultFor(Mark.X));
        Assert.Equal(CellState.Claimed, h.Outcome.Cells[4].State); // the board so far is kept
    }

    [Fact]
    public void LeavingDuringTheCountdown_IsAForfeit()
    {
        var h = new EngineHarness(DifficultyMode.Easy);
        h.Start();

        h.Handle(new LeaveInput(UserO));

        Assert.Equal((EndReason.Forfeit, Mark.X), (h.Outcome!.EndReason, h.Outcome.Winner));
        Assert.Null(h.Outcome.FirstPickerParticipantId);
    }

    [Fact]
    public void InputsAfterTheEnd_AreIgnored_ExceptRejoin()
    {
        var h = new EngineHarness(DifficultyMode.Easy);
        h.Start();
        h.Handle(new LeaveInput(UserO));
        var sent = h.Sent.Count;

        h.Fire(TimerKind.Countdown);
        h.Handle(new RejoinInput(UserX));

        Assert.Equal(sent + 1, h.Sent.Count);
        Assert.Equal(MatchPhase.Finished, ((MatchStateDto)h.Last(UserX, nameof(IMatchClient.StateSync))[0]!).Phase);
    }
}
