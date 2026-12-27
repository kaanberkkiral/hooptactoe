using HoopTacToe.Application.Abstractions;
using HoopTacToe.Application.Abstractions.Identity;
using HoopTacToe.Application.Abstractions.Persistence;
using HoopTacToe.Application.Game;
using HoopTacToe.Application.Players;
using HoopTacToe.Application.Ratings;
using HoopTacToe.Domain.Entities;
using HoopTacToe.Domain.Enums;
using HoopTacToe.Domain.Rules;
using Microsoft.Extensions.DependencyInjection;

namespace HoopTacToe.Application.Matches;

/// <summary>Database side of a match: the board when it starts, the result and ratings when it ends.</summary>
public interface IMatchResultService
{
    /// <summary>
    /// Saves result, cells, attempts and rating changes in one transaction (PROJECT.md §3.8). Idempotent: if the match
    /// was already saved nothing changes and the result is empty. Returns the rating change per user id.
    /// </summary>
    Task<IReadOnlyDictionary<int, RatingChange>> SaveAsync(MatchSetup setup, MatchOutcome outcome, CancellationToken cancellationToken = default);
}

/// <summary>Creates and stores a new match: grid, X/O, participants with their current ratings, board and options.</summary>
internal sealed class MatchFactory(
    IServiceScopeFactory scopes,
    IGridGenerator generator,
    IPlayerIndexProvider indexProvider,
    IClock clock)
{
    /// <param name="startedAt">Start time to store; the current time if null (the demo seed backdates its matches).</param>
    public async Task<MatchSetup> CreateAsync(
        int userA, int userB, DifficultyMode mode, Random random, DateTimeOffset? startedAt = null, CancellationToken cancellationToken = default)
    {
        var index = indexProvider.Current;
        var grid = generator.Generate(mode);
        var (userX, userO) = random.Next(2) == 0 ? (userA, userB) : (userB, userA);

        await using var scope = scopes.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var accounts = await services.GetRequiredService<IUserAccountStore>().GetByIdsAsync([userX, userO], cancellationToken);
        var ratings = services.GetRequiredService<IRatingRepository>();

        var match = new Match { Mode = mode, Status = MatchStatus.Running, StartedAt = startedAt ?? clock.UtcNow };
        foreach (var (userId, mark) in new[] { (userX, Mark.X), (userO, Mark.O) })
        {
            var rating = await ratings.GetAsync(userId, mode, cancellationToken)
                ?? throw new InvalidOperationException($"User {userId} has no {mode} rating.");
            match.Participants.Add(new MatchParticipant { UserId = userId, Mark = mark, RatingBefore = rating.Points });
        }

        for (var position = 0; position < BoardLines.Size; position++)
        {
            match.BoardTeams.Add(new BoardTeam { TeamId = grid.RowTeamIds[position], Axis = BoardAxis.Row, Position = (byte)position });
            match.BoardTeams.Add(new BoardTeam { TeamId = grid.ColumnTeamIds[position], Axis = BoardAxis.Column, Position = (byte)position });
        }

        foreach (var cell in grid.Cells)
        {
            match.Cells.Add(new Cell
            {
                Row = (byte)cell.Row,
                Col = (byte)cell.Col,
                State = CellState.Unopened,
                TargetPlayerId = cell.TargetPlayerId,
                Options = cell.Options
                    .Select(o => new QuestionOption { PlayerId = o.PlayerId, OptionKey = o.Key, IsCorrect = o.IsCorrect })
                    .ToList(),
            });
        }

        await services.GetRequiredService<IMatchRepository>().CreateAsync(match, cancellationToken);
        await services.GetRequiredService<IUnitOfWork>().SaveChangesAsync(cancellationToken);

        MatchPlayer Player(Mark mark)
        {
            var participant = match.Participants.Single(p => p.Mark == mark);
            return new MatchPlayer(participant.UserId, accounts[participant.UserId].UserName, mark, participant.Id, participant.RatingBefore);
        }

        var cellIds = match.Cells.OrderBy(c => c.Row).ThenBy(c => c.Col).Select(c => c.Id).ToList();
        return new MatchSetup(match.Id, mode, Player(Mark.X), Player(Mark.O), grid, cellIds, index);
    }
}

internal sealed class MatchResultService(IServiceScopeFactory scopes, IRatingService ratingService) : IMatchResultService
{
    public async Task<IReadOnlyDictionary<int, RatingChange>> SaveAsync(MatchSetup setup, MatchOutcome outcome, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(setup);
        ArgumentNullException.ThrowIfNull(outcome);

        await using var scope = scopes.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var unitOfWork = services.GetRequiredService<IUnitOfWork>();
        var matches = services.GetRequiredService<IMatchRepository>();
        var ratings = services.GetRequiredService<IRatingRepository>();

        var match = new Match
        {
            Id = setup.MatchId,
            Mode = setup.Mode,
            Status = outcome.Status,
            EndReason = outcome.EndReason,
            FirstPickerParticipantId = outcome.FirstPickerParticipantId,
            EndedAt = outcome.EndedAt,
        };

        var changes = new Dictionary<int, RatingChange>();
        var updates = new List<RatingUpdate>();
        foreach (var player in new[] { setup.X, setup.O })
        {
            var participant = new MatchParticipant { Id = player.ParticipantId, UserId = player.UserId, Mark = player.Mark };
            match.Participants.Add(participant);
            if (outcome.ResultFor(player.Mark) is not { } result)
            {
                continue; // abandoned: no rating change
            }

            var rating = await ratings.GetAsync(player.UserId, setup.Mode, cancellationToken)
                ?? throw new InvalidOperationException($"User {player.UserId} has no {setup.Mode} rating.");
            var change = ratingService.CalculateChange(rating.Points, rating.FloorReached, result);
            (participant.Result, participant.RatingAfter) = (result, change.Points);
            changes[player.UserId] = change;
            updates.Add(new RatingUpdate(player.UserId, result, change.Points, change.FloorReached));
        }

        var cells = outcome.Cells.Select((c, i) => new Cell
        {
            Row = (byte)c.Row,
            Col = (byte)c.Col,
            State = c.State,
            TargetPlayerId = setup.Grid.Cells[i].TargetPlayerId,
            PickedByParticipantId = c.PickedByParticipantId,
            ClaimedByParticipantId = c.ClaimedByParticipantId,
            OpenOrder = c.OpenOrder,
            OpenedAt = c.OpenedAt,
            ResolvedAt = c.ResolvedAt,
        }).ToList();

        var attempts = outcome.Attempts.Select(a => new AnswerAttempt
        {
            CellId = a.CellId,
            ParticipantId = a.ParticipantId,
            SelectedPlayerId = a.SelectedPlayerId,
            SubmittedText = a.SubmittedText,
            ReceivedAt = a.ReceivedAt,
            Outcome = a.Outcome,
        }).ToList();

        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        if (!await matches.SaveResultAsync(match, cells, attempts, cancellationToken))
        {
            await transaction.RollbackAsync(cancellationToken);
            return new Dictionary<int, RatingChange>();
        }

        await ratings.ApplyResultAsync(setup.Mode, updates, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return changes;
    }
}
