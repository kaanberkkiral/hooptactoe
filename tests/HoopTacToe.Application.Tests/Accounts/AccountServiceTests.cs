using HoopTacToe.Application.Abstractions.Identity;
using HoopTacToe.Application.Accounts;
using HoopTacToe.Application.Ratings;
using HoopTacToe.Domain.Enums;
using Microsoft.Extensions.Options;

namespace HoopTacToe.Application.Tests.Accounts;

public class AccountServiceTests
{
    private readonly FakeAccountStore store = new();
    private readonly FakeRatingRepository ratings = new();
    private readonly FakeUnitOfWork unitOfWork = new();
    private readonly FakeBanRepository bans = new();
    private readonly FakeMatches matches = new();

    [Fact]
    public async Task Register_WithABannedEmail_IsRefusedInAnySpelling()
    {
        bans.Bans.Add(new() { UserName = "cheater", EmailHash = AccountFixtures.BannedEmails(bans).Hash("cheater@example.com") });

        var result = await Service().RegisterAsync(new RegisterRequest("newname", " Cheater@Example.com ", "password1", "password1"));

        Assert.Equal(AccountField.Email, Assert.Single(result.Errors).Field);
        Assert.Empty(store.Users);
    }

    [Fact]
    public async Task Register_CreatesUserAndOneRatingPerModeAtStartPoints()
    {
        var result = await Service().RegisterAsync(new RegisterRequest(" kaanbk ", "kaan@example.com", "password1", "password1"));

        Assert.True(result.Succeeded);
        Assert.Equal("kaanbk", store.Users[result.UserId!.Value].UserName); // trimmed
        Assert.Equal(3, ratings.Ratings.Count);
        Assert.All(ratings.Ratings, r => Assert.Equal(800, r.Points));
        Assert.Equal(1, unitOfWork.Commits);
    }

    [Theory]
    [InlineData("ab", "a@b.co", "password1", "password1", AccountField.UserName)] // too short
    [InlineData("averyveryverylongname1", "a@b.co", "password1", "password1", AccountField.UserName)]
    [InlineData("kaan berk", "a@b.co", "password1", "password1", AccountField.UserName)] // space
    [InlineData("Deleted-7", "a@b.co", "password1", "password1", AccountField.UserName)] // reserved for anonymized accounts
    [InlineData("kaanbk", "not-an-email", "password1", "password1", AccountField.Email)]
    [InlineData("kaanbk", "a@localhost", "password1", "password1", AccountField.Email)]
    [InlineData("kaanbk", "a@b.co", "short", "short", AccountField.Password)]
    [InlineData("kaanbk", "a@b.co", "password1", "password2", AccountField.ConfirmPassword)]
    public async Task Register_ReportsTheFieldOfEachError(string userName, string email, string password, string confirm, AccountField field)
    {
        var result = await Service().RegisterAsync(new RegisterRequest(userName, email, password, confirm));

        Assert.False(result.Succeeded);
        Assert.Equal(field, Assert.Single(result.Errors).Field);
        Assert.Empty(store.Users);
        Assert.Equal(0, unitOfWork.Commits);
    }

    [Fact]
    public async Task Register_ReportsAllInvalidFieldsAtOnce()
    {
        var result = await Service().RegisterAsync(new RegisterRequest(null, null, null, "x"));

        Assert.Equal(
            [AccountField.UserName, AccountField.Email, AccountField.Password, AccountField.ConfirmPassword],
            result.Errors.Select(e => e.Field));
    }

    [Fact]
    public async Task Register_DuplicateName_RollsBackWithoutRatings()
    {
        store.Add("kaanbk");

        var result = await Service().RegisterAsync(new RegisterRequest("KaanBK", "other@example.com", "password1", "password1"));

        Assert.Equal(AccountField.UserName, Assert.Single(result.Errors).Field);
        Assert.Empty(ratings.Ratings);
        Assert.Equal((0, 1), (unitOfWork.Commits, unitOfWork.Rollbacks));
    }

    [Fact]
    public async Task GetMe_ReturnsRatingsWithRanks()
    {
        var user = store.Add("kaanbk");
        ratings.Ratings.Add(new() { UserId = user.Id, Mode = DifficultyMode.Hard, Points = 1260, Wins = 30 });
        ratings.Ratings.Add(new() { UserId = user.Id, Mode = DifficultyMode.Easy, Points = 800 });

        var me = await Service().GetMeAsync(user.Id);

        Assert.Equal("kaanbk", me!.UserName);
        Assert.Equal(
            [(DifficultyMode.Easy, "Rookie", 1), (DifficultyMode.Hard, "All-Star", 1)],
            me.Ratings.Select(r => (r.Mode, r.Rank, r.Stars)));
    }

    [Fact]
    public async Task Delete_AnonymizesAndRemovesRatings()
    {
        var user = store.Add("kaanbk");
        await ratings.CreateForUserAsync(user.Id, 800);

        await Service().DeleteAsync(user.Id);

        Assert.Equal(new UserAccount(user.Id, $"deleted-{user.Id}", null, false), store.Users[user.Id]);
        Assert.Empty(ratings.Ratings);
        Assert.Null(await Service().GetMeAsync(user.Id));
        Assert.Equal(1, unitOfWork.Commits);
    }

    private AccountService Service() => new(
        store,
        ratings,
        new RatingService(Options.Create(new RatingOptions())),
        unitOfWork,
        matches,
        AccountFixtures.BannedEmails(bans),
        AccountFixtures.Remover(store, ratings, unitOfWork, matches),
        Options.Create(new AccountOptions()));
}
