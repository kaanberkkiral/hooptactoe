using HoopTacToe.Application.Abstractions.Persistence;
using HoopTacToe.Application.Accounts;
using HoopTacToe.Domain.Entities;
using HoopTacToe.Domain.Enums;
using Microsoft.Extensions.Options;

namespace HoopTacToe.Application.Tests.Accounts;

public class ListingServiceTests
{
    [Fact]
    public async Task Leaderboard_PagesAndAddsTheCallersRow()
    {
        var ratings = new FakeRatingRepository();
        for (var i = 1; i <= 5; i++)
        {
            ratings.Leaderboard.Add(new RankedRating(i, 100 + i, $"user{i}", 1300 - i * 10, 5, 0, 1));
        }

        var service = new LeaderboardService(ratings, Options.Create(new AccountOptions { LeaderboardPageSize = 2 }));

        var page1 = await service.GetAsync(DifficultyMode.Hard, 1, currentUserId: 104);
        var page3 = await service.GetAsync(DifficultyMode.Hard, 3, currentUserId: 999);

        Assert.Equal(["user1", "user2"], page1.Entries.Items.Select(e => e.UserName));
        Assert.True(page1.Entries.HasMore);
        Assert.Equal((4, "All-Star", 1), (page1.Me!.Position, page1.Me.Rating.Rank, page1.Me.Rating.Stars)); // 1260
        Assert.False(page3.Entries.HasMore);
        Assert.Null(page3.Me); // no finished match in this mode
    }

    [Fact]
    public async Task History_ShowsTheUsersSideAndHidesDeletedOpponents()
    {
        var store = new FakeAccountStore();
        var me = store.Add("kaanbk");
        var active = store.Add("mert");
        var deleted = store.Add("deleted-3", active: false);
        var matches = new FakeMatchRepository(
            NewMatch(1, (me.Id, Mark.X, MatchResult.Win, 800, 820), (active.Id, Mark.O, MatchResult.Loss, 800, 800)),
            NewMatch(2, (deleted.Id, Mark.X, MatchResult.Win, 900, 920), (me.Id, Mark.O, MatchResult.Loss, 820, 820)),
            NewMatch(3, (me.Id, Mark.X, MatchResult.Draw, 820, 825), (active.Id, Mark.O, MatchResult.Draw, 800, 805)));

        var service = new ProfileService(store, matches, new FakeRatingRepository(), Options.Create(new AccountOptions { HistoryPageSize = 2 }));

        var page = await service.GetHistoryAsync("KAANBK", 1);

        Assert.True(page!.HasMore);
        Assert.Equal(
            [(1, MatchResult.Win, Mark.X, "mert", 820), (2, MatchResult.Loss, Mark.O, "Deleted player", 820)],
            page.Items.Select(i => (i.MatchId, i.Result!.Value, i.Mark, i.OpponentName, i.RatingAfter!.Value)));
    }

    [Fact]
    public async Task History_OfUnknownOrDeletedUser_IsNull()
    {
        var store = new FakeAccountStore();
        store.Add("deleted-1", active: false);
        var service = new ProfileService(store, new FakeMatchRepository(), new FakeRatingRepository(), Options.Create(new AccountOptions()));

        Assert.Null(await service.GetHistoryAsync("nobody", 1));
        Assert.Null(await service.GetHistoryAsync("deleted-1", 1));
    }

    private static Match NewMatch(int id, params (int UserId, Mark Mark, MatchResult Result, int Before, int After)[] participants) => new()
    {
        Id = id,
        Mode = DifficultyMode.Medium,
        Status = MatchStatus.Finished,
        EndReason = EndReason.Line,
        StartedAt = DateTimeOffset.UnixEpoch.AddDays(id),
        Participants = participants.Select(p => new MatchParticipant
        {
            UserId = p.UserId,
            Mark = p.Mark,
            Result = p.Result,
            RatingBefore = p.Before,
            RatingAfter = p.After,
        }).ToList(),
    };

    private sealed class FakeMatchRepository(params Match[] matches) : IMatchRepository
    {
        public Task<IReadOnlyList<Match>> GetHistoryAsync(int userId, int page, int pageSize, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<Match>>(matches
                .Where(m => m.Participants.Any(p => p.UserId == userId))
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToList());

        public Task CreateAsync(Match match, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<bool> SaveResultAsync(Match match, IReadOnlyCollection<Cell> cells, IReadOnlyCollection<AnswerAttempt> attempts, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<int> MarkRunningAsCancelledAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }
}
