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
    public void Typo_WithinTheLimit_IsRecognized()
    {
        // swapped, missing, wrong and doubled letters, also two at once, in any word order
        foreach (var typed in new[] { "Lebron Jmaes", "Lebrn James", "Lebrun James", "Lebronn James", "Lebrn Jmaes", "Jmaes Lebron" })
        {
            Assert.Equal(new AnswerCheck(AttemptOutcome.Correct, 1), Validator().ValidateText(index, LalMia, typed));
        }
    }

    [Fact]
    public void Typo_BeyondTheLimit_IsWrong()
    {
        Assert.Equal(new AnswerCheck(AttemptOutcome.Wrong), Validator().ValidateText(index, LalMia, "Lbrn Jams")); // three mistakes
        Assert.Equal(new AnswerCheck(AttemptOutcome.Wrong), Validator(maxTypos: 1).ValidateText(index, LalMia, "Lebrn Jmaes"));
    }

    [Fact]
    public void TwoNamesTooClose_AreAmbiguous()
    {
        // one letter away from both Bobby Jones and Robby Jones
        var names = new TestIndex().WithTeams(3).Player(1, "Bobby Jones", false, false, Lal, Mia).Player(2, "Robby Jones", false, false, Cle).Build();

        Assert.Equal(new AnswerCheck(AttemptOutcome.Ambiguous), Validator().ValidateText(names, LalMia, "Obby Jones"));
    }

    [Fact]
    public void ClearBestName_IsNotAmbiguous()
    {
        var names = new TestIndex().WithTeams(3).Player(1, "Bobby Jones", false, false, Lal, Mia).Player(2, "Robby Jones", false, false, Cle).Build();

        Assert.Equal(new AnswerCheck(AttemptOutcome.Correct, 1), Validator().ValidateText(names, LalMia, "Boby Jones"));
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

    private static AnswerValidator Validator(int maxTypos = 2) =>
        new(Options.Create(new GameOptions { NameMaxTypos = maxTypos }));
}
