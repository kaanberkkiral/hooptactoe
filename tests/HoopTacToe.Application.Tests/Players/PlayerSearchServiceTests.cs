using HoopTacToe.Application.Abstractions;
using HoopTacToe.Application.Accounts;
using HoopTacToe.Application.Players;
using HoopTacToe.Application.Tests.Game;
using Microsoft.Extensions.Options;

namespace HoopTacToe.Application.Tests.Players;

public class PlayerSearchServiceTests
{
    private readonly PlayerIndex index = new TestIndex().WithTeams(2)
        .Player(1, "LeBron James", true, true, 1)
        .Player(2, "Bruce James", false, false, 1)
        .Player(3, "James Harden", true, true, 2)
        .Player(4, "Mike James", false, false, 2)
        .Player(5, "Larry Bird", true, true, 1)
        .Build();

    [Fact]
    public void EveryTypedWord_MustStartAWordOfTheName()
    {
        Assert.Equal(["LeBron James"], Names("leb jam"));
        Assert.Equal(["LeBron James"], Names("James LeB"));
    }

    [Fact]
    public void WellKnownPlayers_ComeFirst()
    {
        Assert.Equal(["James Harden", "LeBron James", "Bruce James", "Mike James"], Names("james"));
    }

    [Fact]
    public void TooShortText_GivesNothing()
    {
        Assert.Empty(Names("j"));
        Assert.Empty(Names(null));
    }

    [Fact]
    public void Typos_AreFilledInByTheMatcher()
    {
        var matcher = new FakeMatcher(("lary bird", "larry bird", 90));

        Assert.Equal(["Larry Bird"], Names("lary bird", matcher));
    }

    [Fact]
    public void Results_AreLimited()
    {
        Assert.Equal(2, Service(options: new AccountOptions { PlayerSearchMaxResults = 2 }).Suggest("james").Count);
    }

    private string[] Names(string? text, INameMatcher? matcher = null) =>
        Service(matcher).Suggest(text).Select(s => s.FullName).ToArray();

    private PlayerSearchService Service(INameMatcher? matcher = null, AccountOptions? options = null) =>
        new(TestIndex.ProviderFor(index), matcher ?? new FakeMatcher(), Options.Create(options ?? new AccountOptions()));

    private sealed class FakeMatcher(params (string Query, string Name, int Score)[] scores) : INameMatcher
    {
        public int Score(string normalizedQuery, string normalizedName) =>
            scores.FirstOrDefault(s => s.Query == normalizedQuery && s.Name == normalizedName).Score;
    }
}
