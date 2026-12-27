using HoopTacToe.Application.Abstractions.Persistence;
using HoopTacToe.Domain.Entities;
using HoopTacToe.Domain.Enums;
using HoopTacToe.Persistence;
using HoopTacToe.Persistence.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace HoopTacToe.Integration.Tests.Persistence;

[Collection(SqlServerCollection.Name)]
public class MatchRepositoryTests(SqlServerFixture fixture)
{
    [Fact]
    [Trait("Category", "NFR-R5")]
    public async Task SaveResult_WritesResultOnce_AndRatingsAreAppliedOnce()
    {
        await using var database = await fixture.CreateDatabaseAsync();
        var (matchId, userX, userO) = await CreateRunningMatchAsync(database);

        Assert.True(await SaveFinishedMatchAsync(database, matchId));
        Assert.False(await SaveFinishedMatchAsync(database, matchId)); // second save is ignored

        await using var scope = database.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<HoopTacToeDbContext>();
        var match = await db.Matches.Include(m => m.Participants).SingleAsync(m => m.Id == matchId);
        var ratings = scope.ServiceProvider.GetRequiredService<IRatingRepository>();
        var winner = (await ratings.GetAsync(userX, DifficultyMode.Medium))!;
        var loser = (await ratings.GetAsync(userO, DifficultyMode.Medium))!;

        Assert.Equal(MatchStatus.Finished, match.Status);
        Assert.Equal(EndReason.Line, match.EndReason);
        Assert.Equal(MatchResult.Win, match.Participants.Single(p => p.UserId == userX).Result);
        Assert.Equal((820, 1, 0, 0), (winner.Points, winner.Wins, winner.Draws, winner.Losses));
        Assert.Equal((800, 0, 0, 1), (loser.Points, loser.Wins, loser.Draws, loser.Losses));

        var claimed = await db.Cells.SingleAsync(c => c.MatchId == matchId && c.Row == 1 && c.Col == 1);
        Assert.Equal(CellState.Claimed, claimed.State);
        Assert.Equal(2, await db.AnswerAttempts.CountAsync(a => a.CellId == claimed.Id));
    }

    [Fact]
    public async Task MarkRunningAsCancelled_CancelsOnlyRunningMatches()
    {
        await using var database = await fixture.CreateDatabaseAsync();
        var (finishedId, _, _) = await CreateRunningMatchAsync(database);
        await SaveFinishedMatchAsync(database, finishedId);
        var (runningId, _, _) = await CreateRunningMatchAsync(database, "third", "fourth");

        await using var scope = database.CreateScope();
        var cancelled = await scope.ServiceProvider.GetRequiredService<IMatchRepository>().MarkRunningAsCancelledAsync();

        var db = scope.ServiceProvider.GetRequiredService<HoopTacToeDbContext>();
        Assert.Equal(1, cancelled);
        Assert.Equal(MatchStatus.Cancelled, (await db.Matches.SingleAsync(m => m.Id == runningId)).Status);
        Assert.Equal(MatchStatus.Finished, (await db.Matches.SingleAsync(m => m.Id == finishedId)).Status);
    }

    [Fact]
    public async Task History_ReturnsEndedMatchesOfUser_NewestFirst()
    {
        await using var database = await fixture.CreateDatabaseAsync();
        var (firstId, userX, _) = await CreateRunningMatchAsync(database);
        await SaveFinishedMatchAsync(database, firstId);
        database.Clock.Advance(TimeSpan.FromHours(1));
        var (secondId, _, _) = await CreateRunningMatchAsync(database, "third", "fourth", existingUserX: userX);
        await SaveFinishedMatchAsync(database, secondId);
        database.Clock.Advance(TimeSpan.FromHours(1));
        await CreateRunningMatchAsync(database, "fifth", "sixth", existingUserX: userX); // still running: not in history

        await using var scope = database.CreateScope();
        var matches = scope.ServiceProvider.GetRequiredService<IMatchRepository>();

        var page1 = await matches.GetHistoryAsync(userX, page: 1, pageSize: 1);
        var page2 = await matches.GetHistoryAsync(userX, page: 2, pageSize: 1);

        Assert.Equal(secondId, Assert.Single(page1).Id);
        Assert.Equal(firstId, Assert.Single(page2).Id);
        Assert.Equal(2, page1[0].Participants.Count);
    }

    [Fact]
    public async Task Leaderboard_OrdersByPointsThenWins()
    {
        await using var database = await fixture.CreateDatabaseAsync();
        await using var scope = database.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<HoopTacToeDbContext>();
        var a = await CreateUserAsync(scope, "alpha");
        var b = await CreateUserAsync(scope, "bravo");
        var c = await CreateUserAsync(scope, "charlie");
        db.Ratings.AddRange(
            new Rating { UserId = a, Mode = DifficultyMode.Hard, Points = 900, Wins = 2 },
            new Rating { UserId = b, Mode = DifficultyMode.Hard, Points = 900, Wins = 5 },
            new Rating { UserId = c, Mode = DifficultyMode.Hard, Points = 1020, Wins = 1 },
            new Rating { UserId = c, Mode = DifficultyMode.Easy, Points = 2000, Wins = 9 });
        await db.SaveChangesAsync();

        var board = await scope.ServiceProvider.GetRequiredService<IRatingRepository>()
            .GetLeaderboardAsync(DifficultyMode.Hard, page: 1, pageSize: 10);

        Assert.Equal([c, b, a], board.Select(r => r.UserId));
    }

    private static async Task<(int MatchId, int UserX, int UserO)> CreateRunningMatchAsync(
        TestDatabase database,
        string nameX = "first",
        string nameO = "second",
        int? existingUserX = null)
    {
        await using var scope = database.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<HoopTacToeDbContext>();

        var userX = existingUserX ?? await CreateUserAsync(scope, nameX);
        var userO = await CreateUserAsync(scope, nameO);
        foreach (var user in existingUserX is null ? new[] { userX, userO } : [userO])
        {
            db.Ratings.Add(new Rating { UserId = user, Mode = DifficultyMode.Medium, Points = 800 });
        }

        var teams = await db.Teams.OrderBy(t => t.Id).ToListAsync();
        if (teams.Count == 0)
        {
            teams = new[] { "ATL", "BOS", "BRK", "CHI", "CLE", "DAL" }.Select(DbContextTests.NewTeam).ToList();
            db.Teams.AddRange(teams);
        }

        var player = await db.Players.FirstOrDefaultAsync() ?? NbaDataRepositoryTests.NewPlayer("tester01", "Test Player");

        var match = new Match { Mode = DifficultyMode.Medium, Status = MatchStatus.Running, StartedAt = database.Clock.UtcNow };
        match.Participants.Add(new MatchParticipant { UserId = userX, Mark = Mark.X, RatingBefore = 800 });
        match.Participants.Add(new MatchParticipant { UserId = userO, Mark = Mark.O, RatingBefore = 800 });
        for (byte i = 0; i < 3; i++)
        {
            match.BoardTeams.Add(new BoardTeam { Team = teams[i], Axis = BoardAxis.Row, Position = i });
            match.BoardTeams.Add(new BoardTeam { Team = teams[i + 3], Axis = BoardAxis.Column, Position = i });
        }

        for (byte row = 0; row < 3; row++)
        {
            for (byte col = 0; col < 3; col++)
            {
                var cell = new Cell { Row = row, Col = col, State = CellState.Unopened, TargetPlayer = player };
                cell.Options.Add(new QuestionOption { Player = player, OptionKey = 'A', IsCorrect = true });
                match.Cells.Add(cell);
            }
        }

        await scope.ServiceProvider.GetRequiredService<IMatchRepository>().CreateAsync(match);
        await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync();

        return (match.Id, userX, userO);
    }

    /// <summary>X claims the center cell and wins by a line (+20); O loses below 1000 (no change).</summary>
    private static async Task<bool> SaveFinishedMatchAsync(TestDatabase database, int matchId)
    {
        await using var scope = database.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<HoopTacToeDbContext>();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var matches = scope.ServiceProvider.GetRequiredService<IMatchRepository>();
        var ratings = scope.ServiceProvider.GetRequiredService<IRatingRepository>();

        // The live engine works on a detached copy of the match.
        var match = await db.Matches.AsNoTracking()
            .Include(m => m.Participants)
            .Include(m => m.Cells)
            .SingleAsync(m => m.Id == matchId);
        var x = match.Participants.Single(p => p.Mark == Mark.X);
        var o = match.Participants.Single(p => p.Mark == Mark.O);
        var center = match.Cells.Single(c => c.Row == 1 && c.Col == 1);

        match.Status = MatchStatus.Finished;
        match.EndReason = EndReason.Line;
        match.FirstPickerParticipantId = x.Id;
        (x.Result, x.RatingAfter) = (MatchResult.Win, 820);
        (o.Result, o.RatingAfter) = (MatchResult.Loss, 800);
        center.State = CellState.Claimed;
        center.PickedByParticipantId = x.Id;
        center.ClaimedByParticipantId = x.Id;
        center.OpenOrder = 1;

        AnswerAttempt[] attempts =
        [
            new() { CellId = center.Id, ParticipantId = o.Id, SelectedPlayerId = center.TargetPlayerId, ReceivedAt = database.Clock.UtcNow, Outcome = AttemptOutcome.Wrong },
            new() { CellId = center.Id, ParticipantId = x.Id, SelectedPlayerId = center.TargetPlayerId, ReceivedAt = database.Clock.UtcNow, Outcome = AttemptOutcome.Correct },
        ];

        await using var transaction = await unitOfWork.BeginTransactionAsync();
        var saved = await matches.SaveResultAsync(match, [center], attempts);
        if (saved)
        {
            await ratings.ApplyResultAsync(match.Mode, [
                new RatingUpdate(x.UserId, MatchResult.Win, 820, false),
                new RatingUpdate(o.UserId, MatchResult.Loss, 800, false),
            ]);
        }

        await unitOfWork.SaveChangesAsync();
        await transaction.CommitAsync();
        return saved;
    }

    private static async Task<int> CreateUserAsync(AsyncServiceScope scope, string name)
    {
        var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        var user = new AppUser { UserName = name, Email = $"{name}@test.local" };
        var result = await users.CreateAsync(user, "Test#Password1");
        Assert.True(result.Succeeded, string.Join(", ", result.Errors.Select(e => e.Description)));
        return user.Id;
    }
}
