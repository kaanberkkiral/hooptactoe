using HoopTacToe.Application.Abstractions;
using HoopTacToe.Application.Abstractions.Identity;
using HoopTacToe.Application.Accounts;
using HoopTacToe.Application.Matches;
using HoopTacToe.Application.Players;
using HoopTacToe.Domain.Enums;
using HoopTacToe.Domain.Rules;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace HoopTacToe.Application.Demo;

public enum DemoSeedStatus
{
    Seeded,
    AlreadySeeded,
}

public sealed record DemoSeedResult(DemoSeedStatus Status, int Users, int Matches);

public interface IDemoSeedService
{
    /// <summary>
    /// Registers the demo users and plays their configured results as finished matches on real boards, through the same
    /// match and rating services as live games. Does nothing if all demo users exist; fails if only some exist.
    /// </summary>
    Task<DemoSeedResult> SeedAsync(CancellationToken cancellationToken = default);
}

internal sealed class DemoSeedService(
    IServiceScopeFactory scopes,
    IPlayerIndexProvider indexProvider,
    MatchFactory matchFactory,
    IMatchResultService results,
    IClock clock,
    IOptions<DemoSeedOptions> options) : IDemoSeedService
{
    public async Task<DemoSeedResult> SeedAsync(CancellationToken cancellationToken = default)
    {
        var settings = options.Value;
        if (string.IsNullOrEmpty(settings.Password))
        {
            throw new InvalidOperationException(
                "Set the demo password first: dotnet user-secrets set \"DemoSeed:Password\" \"<password>\" --project src/HoopTacToe.Web");
        }

        if (indexProvider.Current.Pairs.Count == 0)
        {
            throw new InvalidOperationException("No player data: import the dataset before seeding the demo.");
        }

        await using var scope = scopes.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var accounts = services.GetRequiredService<IUserAccountStore>();

        var existing = 0;
        foreach (var user in settings.Users)
        {
            existing += await accounts.FindByUserNameAsync(user.UserName, cancellationToken) is null ? 0 : 1;
        }

        if (existing == settings.Users.Count)
        {
            return new DemoSeedResult(DemoSeedStatus.AlreadySeeded, existing, 0);
        }

        if (existing > 0)
        {
            throw new InvalidOperationException("Some demo users already exist; delete them or rename the demo users before seeding again.");
        }

        var random = new Random(1);
        var plan = DemoSchedule.Plan(settings.Users, random);
        var userIds = new List<int>();
        foreach (var user in settings.Users)
        {
            var email = $"{user.UserName}@{settings.EmailDomain}";
            var created = await services.GetRequiredService<IAccountService>().RegisterAsync(
                new RegisterRequest(user.UserName, email, settings.Password, settings.Password), cancellationToken);
            if (!created.Succeeded)
            {
                throw new InvalidOperationException($"Demo user {user.UserName}: {string.Join(" ", created.Errors.Select(e => e.Message))}");
            }

            userIds.Add(created.UserId!.Value);
            if (user.IsAdmin)
            {
                await accounts.MakeAdminAsync(user.UserName, cancellationToken);
            }
        }

        var spacing = TimeSpan.FromMinutes(settings.MatchSpacingMinutes);
        var length = TimeSpan.FromMinutes(settings.MatchMinutes);
        var firstStart = clock.UtcNow - length - spacing * (plan.Count - 1);
        for (var i = 0; i < plan.Count; i++)
        {
            var match = plan[i];
            var startedAt = firstStart + spacing * i;
            var setup = await matchFactory.CreateAsync(
                userIds[match.First], userIds[match.Second], match.Mode, random, startedAt, cancellationToken);
            await results.SaveAsync(setup, Outcome(setup, match, userIds, startedAt, length, random), cancellationToken);
        }

        return new DemoSeedResult(DemoSeedStatus.Seeded, userIds.Count, plan.Count);
    }

    private static MatchOutcome Outcome(
        MatchSetup setup, DemoMatch match, List<int> userIds, DateTimeOffset startedAt, TimeSpan length, Random random)
    {
        var winner = match.Winner is { } index ? (userIds[index] == setup.X.UserId ? Mark.X : Mark.O) : (Mark?)null;
        var board = DemoSchedule.Board(winner, random);
        var claimed = Enumerable.Range(0, BoardLines.CellCount).Where(i => board[i] is not null).ToList();
        var step = length / (claimed.Count + 1);

        var cells = Enumerable.Range(0, BoardLines.CellCount).Select(i =>
        {
            var (row, col) = (i / BoardLines.Size, i % BoardLines.Size);
            if (board[i] is not { } mark)
            {
                return new CellOutcome(row, col, CellState.Unopened, null, null, null, null, null);
            }

            var participant = mark == Mark.X ? setup.X.ParticipantId : setup.O.ParticipantId;
            var order = claimed.IndexOf(i) + 1;
            var openedAt = startedAt + step * order;
            return new CellOutcome(row, col, CellState.Claimed, participant, participant, (byte)order, openedAt, openedAt + step / 2);
        }).ToList();

        var line = winner is { } mark
            ? BoardLines.All.First(l => l.All(i => board[i] == mark)).Select(i => new CellRefDto(i / BoardLines.Size, i % BoardLines.Size)).ToList()
            : null;
        return new MatchOutcome(
            MatchStatus.Finished,
            winner is null ? EndReason.Draw : EndReason.Line,
            winner,
            line,
            setup.X.ParticipantId,
            cells,
            [],
            startedAt + length);
    }
}
