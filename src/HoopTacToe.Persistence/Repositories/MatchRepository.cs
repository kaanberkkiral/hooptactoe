using HoopTacToe.Application.Abstractions;
using HoopTacToe.Application.Abstractions.Persistence;
using HoopTacToe.Domain.Entities;
using HoopTacToe.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace HoopTacToe.Persistence.Repositories;

internal sealed class MatchRepository(HoopTacToeDbContext db, IClock clock) : IMatchRepository
{
    public Task CreateAsync(Match match, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(match);

        db.Matches.Add(match);
        return Task.CompletedTask;
    }

    public async Task<bool> SaveResultAsync(
        Match match,
        IReadOnlyCollection<Cell> cells,
        IReadOnlyCollection<AnswerAttempt> attempts,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(match);
        ArgumentNullException.ThrowIfNull(cells);
        ArgumentNullException.ThrowIfNull(attempts);

        if (match.Status == MatchStatus.Running)
        {
            throw new ArgumentException("The final status of a match cannot be Running.", nameof(match));
        }

        var now = clock.UtcNow;

        // Atomic Running → final guard: a second save of the same match updates no row and changes nothing.
        var updated = await db.Matches
            .Where(m => m.Id == match.Id && m.Status == MatchStatus.Running)
            .ExecuteUpdateAsync(
                s => s
                    .SetProperty(m => m.Status, match.Status)
                    .SetProperty(m => m.EndReason, match.EndReason)
                    .SetProperty(m => m.EndedAt, match.EndedAt ?? now)
                    .SetProperty(m => m.FirstPickerParticipantId, match.FirstPickerParticipantId)
                    .SetProperty(m => m.UpdatedAt, now),
                cancellationToken);

        if (updated == 0)
        {
            return false;
        }

        var results = match.Participants.ToDictionary(p => p.Id);
        var participants = await db.MatchParticipants
            .Where(p => p.MatchId == match.Id)
            .ToListAsync(cancellationToken);

        foreach (var participant in participants)
        {
            if (results.TryGetValue(participant.Id, out var result))
            {
                participant.Result = result.Result;
                participant.RatingAfter = result.RatingAfter;
            }
        }

        var finalCells = cells.ToDictionary(c => (c.Row, c.Col));
        var storedCells = await db.Cells
            .Where(c => c.MatchId == match.Id)
            .ToListAsync(cancellationToken);

        foreach (var cell in storedCells)
        {
            if (finalCells.TryGetValue((cell.Row, cell.Col), out var final))
            {
                cell.State = final.State;
                cell.TargetPlayerId = final.TargetPlayerId;
                cell.PickedByParticipantId = final.PickedByParticipantId;
                cell.ClaimedByParticipantId = final.ClaimedByParticipantId;
                cell.OpenOrder = final.OpenOrder;
                cell.OpenedAt = final.OpenedAt;
                cell.ResolvedAt = final.ResolvedAt;
            }
        }

        db.AnswerAttempts.AddRange(attempts);

        return true;
    }

    public Task<int> MarkRunningAsCancelledAsync(CancellationToken cancellationToken = default)
    {
        var now = clock.UtcNow;

        return db.Matches
            .Where(m => m.Status == MatchStatus.Running)
            .ExecuteUpdateAsync(
                s => s
                    .SetProperty(m => m.Status, MatchStatus.Cancelled)
                    .SetProperty(m => m.EndReason, EndReason.Cancelled)
                    .SetProperty(m => m.EndedAt, now)
                    .SetProperty(m => m.UpdatedAt, now),
                cancellationToken);
    }

    public async Task<IReadOnlyList<Match>> GetHistoryAsync(int userId, int page, int pageSize, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(page, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(pageSize, 1);

        return await db.Matches
            .AsNoTracking()
            .Where(m => m.Status != MatchStatus.Running && m.Participants.Any(p => p.UserId == userId))
            .OrderByDescending(m => m.StartedAt)
            .ThenByDescending(m => m.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Include(m => m.Participants)
            .ToListAsync(cancellationToken);
    }
}
