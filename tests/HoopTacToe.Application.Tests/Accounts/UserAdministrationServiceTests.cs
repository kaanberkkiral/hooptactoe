using HoopTacToe.Application.Accounts;

namespace HoopTacToe.Application.Tests.Accounts;

public class UserAdministrationServiceTests
{
    private readonly FakeAccountStore store = new();
    private readonly FakeRatingRepository ratings = new();
    private readonly FakeUnitOfWork unitOfWork = new();
    private readonly FakeBanRepository bans = new();
    private readonly FakeMatches matches = new();
    private readonly FakeConnections connections = new();
    private readonly int adminId;

    public UserAdministrationServiceTests()
    {
        adminId = store.Add("boss").Id;
        store.Admins.Add(adminId);
    }

    [Fact]
    public async Task Ban_DeletesTheAccountAndRemembersOnlyAHashOfTheEmail()
    {
        var user = store.Add("cheater");
        await ratings.CreateForUserAsync(user.Id, 800);

        Assert.Equal(BanStatus.Banned, await Service().BanAsync(adminId, new BanRequest("cheater", " insults ")));

        var ban = Assert.Single(bans.Bans);
        Assert.Equal((user.Id, "cheater", "insults", adminId), (ban.UserId, ban.UserName, ban.Reason, ban.BannedByUserId));
        Assert.Matches("^[0-9A-F]{64}$", ban.EmailHash);
        Assert.True(await AccountFixtures.BannedEmails(bans).IsBannedAsync("CHEATER@example.test"));
        Assert.False(await AccountFixtures.BannedEmails(bans).IsBannedAsync("other@example.test"));
        Assert.Equal($"deleted-{user.Id}", store.Users[user.Id].UserName);
        Assert.Empty(ratings.Ratings);
        Assert.Equal([user.Id], connections.Disconnected);
    }

    [Fact]
    public async Task Ban_ForfeitsTheMatchWhileTheRatingsExistAndTheUserIsLockedOut()
    {
        var user = store.Add("cheater");
        await ratings.CreateForUserAsync(user.Id, 800);
        matches.StartingPolls = 1; // paired just before the ban: wait for the match, then forfeit it
        (bool Active, int Ratings)? seen = null;
        matches.OnForfeit = () => seen = (store.Users[user.Id].IsActive, ratings.Ratings.Count);

        await Service().BanAsync(adminId, new BanRequest("cheater", null));

        Assert.Equal((false, 3), seen);
        Assert.Equal(["cancel queue", "wait", "forfeit"], matches.Calls);
    }

    [Fact]
    public async Task Ban_InterruptedHalfway_CanBeFinished()
    {
        store.Add("cheater");
        matches.OnForfeit = () => throw new InvalidOperationException("server stopped");
        await Assert.ThrowsAsync<InvalidOperationException>(() => Service().BanAsync(adminId, new BanRequest("cheater", null)));
        matches.OnForfeit = null;

        Assert.Equal(BanStatus.Banned, await Service().BanAsync(adminId, new BanRequest("cheater", null)));

        Assert.Single(bans.Bans);
        Assert.Null(store.Users.Values.Single(u => u.Id != adminId).Email);
    }

    [Fact]
    public async Task Ban_RefusesOneselfOtherAdminsUnknownUsersAndLongReasons()
    {
        store.Admins.Add(store.Add("boss2").Id);
        store.Add("cheater");

        Assert.Equal(BanStatus.OwnAccount, await Service().BanAsync(adminId, new BanRequest("Boss", null)));
        Assert.Equal(BanStatus.Administrator, await Service().BanAsync(adminId, new BanRequest("boss2", null)));
        Assert.Equal(BanStatus.UserNotFound, await Service().BanAsync(adminId, new BanRequest("nobody", null)));
        Assert.Equal(BanStatus.UserNotFound, await Service().BanAsync(adminId, new BanRequest(null, null)));
        Assert.Equal(BanStatus.ReasonTooLong, await Service().BanAsync(adminId, new BanRequest("cheater", new string('x', 201))));
        Assert.Empty(bans.Bans);
        Assert.All(store.Users.Values, u => Assert.True(u.IsActive));
    }

    [Fact]
    public async Task Lists_PageTheUsersAndNameTheAdminOfEachBan()
    {
        store.Add("anna");
        store.Add("cheater");
        await Service().BanAsync(adminId, new BanRequest("cheater", null));
        store.Add("zoe");

        var first = await Service().GetUsersAsync(null, 1);
        var second = await Service().GetUsersAsync(" ", 2);

        Assert.Equal(["anna", "boss"], first.Items.Select(u => u.UserName));
        Assert.Equal(["zoe"], second.Items.Select(u => u.UserName));
        Assert.Equal((true, false), (first.HasMore, second.HasMore));
        Assert.True(first.Items[1].IsAdmin);
        var ban = Assert.Single(await Service().GetBansAsync(10));
        Assert.Equal(("cheater", "boss"), (ban.UserName, ban.BannedBy));
    }

    private UserAdministrationService Service() => new(
        store,
        bans,
        AccountFixtures.BannedEmails(bans),
        AccountFixtures.Remover(store, ratings, unitOfWork, matches),
        connections,
        unitOfWork,
        AccountFixtures.Options());
}
