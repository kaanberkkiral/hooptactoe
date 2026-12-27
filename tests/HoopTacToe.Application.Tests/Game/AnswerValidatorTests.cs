using HoopTacToe.Application.Abstractions;
using HoopTacToe.Application.Game;
using HoopTacToe.Application.Players;
using HoopTacToe.Domain.Enums;
using Microsoft.Extensions.Options;

namespace HoopTacToe.Application.Tests.Game;

[Trait("Category", "NFR-S4")]
public class AnswerValidatorTests
{
    private const int Lal = 1, Mia = 2, Cle = 3;

    private static readonly GridCell LalMia = new(0, 0, Lal, Mia, null, []);

    private readonly PlayerIndex index = new TestIndex().WithTeams(3)
        .Player(1, "LeBron James", true, true, Cle, Mia, Lal)
        .Player(2, "Magic Johnson", true, true, Lal)
        .Player(3, "Eddie Jones", true, true, Lal, Mia)
        .Player(4, "Damon Jones", false, false, Mia, Cle)
        .Player(5, "Bobby Jones", false, false, Cle)
        .Player(6, "Bobby Jones", false, false, Lal, Mia) // namesake of player 5
        .Build();

    [Fact]
    public void ExactName_IsCorrectWhenThePlayerPlayedForBoth()
    {
        Assert.Equal(new AnswerCheck(AttemptOutcome.Correct, 1), Validator().ValidateText(index, LalMia, "LeBron James"));
        Assert.Equal(new AnswerCheck(AttemptOutcome.Correct, 1), Validator().ValidateText(index, LalMia, "  lebron   JAMES "));
    }

    [Fact]
    public void ExactName_IsWrongWhenThePlayerDidNot()
    {
        Assert.Equal(new AnswerCheck(AttemptOutcome.Wrong, 2), Validator().ValidateText(index, LalMia, "Magic Johnson"));
    }

    [Fact]
    public void Namesakes_AreCorrectIfAnyOfThemPlayedForBoth()
    {
        Assert.Equal(new AnswerCheck(AttemptOutcome.Correct, 6), Validator().ValidateText(index, LalMia, "Bobby Jones"));
    }

    [Fact]
    public void Typo_AboveTheThreshold_IsRecognized()
    {
        var validator = Validator(("lebron jmaes", "lebron james", 92));

        Assert.Equal(new AnswerCheck(AttemptOutcome.Correct, 1), validator.ValidateText(index, LalMia, "Lebron Jmaes"));
    }

    [Fact]
    public void Typo_BelowTheThreshold_IsWrong()
    {
        var validator = Validator(("lebrn jams", "lebron james", 85));

        Assert.Equal(AttemptOutcome.Wrong, validator.ValidateText(index, LalMia, "Lebrn Jams").Outcome);
    }

    [Fact]
    public void TwoNamesTooClose_AreAmbiguous()
    {
        var validator = Validator(("dmon jones", "damon jones", 95), ("dmon jones", "eddie jones", 93));

        Assert.Equal(new AnswerCheck(AttemptOutcome.Ambiguous), validator.ValidateText(index, LalMia, "Dmon Jones"));
    }

    [Fact]
    public void ClearBestName_IsNotAmbiguous()
    {
        var validator = Validator(("edie jones", "eddie jones", 95), ("edie jones", "damon jones", 91));

        Assert.Equal(new AnswerCheck(AttemptOutcome.Correct, 3), validator.ValidateText(index, LalMia, "Edie Jones"));
    }

    [Theory]
    [InlineData("Jones")] // surname of several players
    [InlineData("Magic")] // one word of one name: the full name is still required
    [InlineData("")]
    [InlineData("  ")]
    public void PartOfANameOrEmpty_IsAmbiguous(string text)
    {
        Assert.Equal(AttemptOutcome.Ambiguous, Validator().ValidateText(index, LalMia, text).Outcome);
    }

    [Fact]
    public void UnknownName_IsWrong()
    {
        Assert.Equal(new AnswerCheck(AttemptOutcome.Wrong), Validator().ValidateText(index, LalMia, "Michael Jordan"));
    }

    [Fact]
    public void ValidateOption_ChecksTheKey()
    {
        var cell = new GridCell(0, 0, Lal, Mia, 1, [new('A', 2, false), new('B', 1, true)]);
        var validator = Validator();

        Assert.Equal(new AnswerCheck(AttemptOutcome.Correct, 1), validator.ValidateOption(cell, 'B'));
        Assert.Equal(new AnswerCheck(AttemptOutcome.Correct, 1), validator.ValidateOption(cell, 'b'));
        Assert.Equal(new AnswerCheck(AttemptOutcome.Wrong, 2), validator.ValidateOption(cell, 'A'));
        Assert.Equal(new AnswerCheck(AttemptOutcome.Wrong), validator.ValidateOption(cell, 'E'));
    }

    private static AnswerValidator Validator(params (string Query, string Name, int Score)[] scores) =>
        new(new FakeMatcher(scores), Options.Create(new GameOptions()));

    /// <summary>100 for equal names, the given scores, 0 otherwise.</summary>
    private sealed class FakeMatcher((string Query, string Name, int Score)[] scores) : INameMatcher
    {
        public int Score(string normalizedQuery, string normalizedName) =>
            normalizedQuery == normalizedName
                ? 100
                : scores.FirstOrDefault(s => s.Query == normalizedQuery && s.Name == normalizedName).Score;
    }
}
