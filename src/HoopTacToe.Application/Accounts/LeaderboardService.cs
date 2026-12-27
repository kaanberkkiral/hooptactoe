using HoopTacToe.Application.Abstractions.Persistence;
using HoopTacToe.Domain.Enums;
using Microsoft.Extensions.Options;

namespace HoopTacToe.Application.Accounts;

public sealed record LeaderboardEntryDto(int Position, string UserName, ModeRatingDto Rating);

/// <summary>A leaderboard page plus the caller's own row (null until the caller finished a match in this mode).</summary>
public sealed record LeaderboardDto(DifficultyMode Mode, PageDto<LeaderboardEntryDto> Entries, LeaderboardEntryDto? Me);

public interface ILeaderboardService
{
    /// <summary>UC-13: players of one mode with at least one finished match, best first, and the caller's position.</summary>
    Task<LeaderboardDto> GetAsync(DifficultyMode mode, int page, int currentUserId, CancellationToken cancellationToken = default);
}

internal sealed class LeaderboardService(IRatingRepository ratings, IOptions<AccountOptions> options) : ILeaderboardService
{
    public async Task<LeaderboardDto> GetAsync(DifficultyMode mode, int page, int currentUserId, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(page, 1);

        var pageSize = options.Value.LeaderboardPageSize;
        var rows = await ratings.GetLeaderboardAsync(mode, page, pageSize + 1, cancellationToken);
        var me = await ratings.GetPositionAsync(currentUserId, mode, cancellationToken);

        var entries = new PageDto<LeaderboardEntryDto>(page, pageSize, rows.Count > pageSize, rows.Take(pageSize).Select(r => ToEntry(mode, r)).ToList());
        return new LeaderboardDto(mode, entries, me is null ? null : ToEntry(mode, me));
    }

    private static LeaderboardEntryDto ToEntry(DifficultyMode mode, RankedRating r) =>
        new(r.Position, r.UserName, AccountService.ToDto(mode, r.Points, r.Wins, r.Draws, r.Losses));
}
