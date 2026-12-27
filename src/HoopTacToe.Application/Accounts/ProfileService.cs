using HoopTacToe.Application.Abstractions.Identity;
using HoopTacToe.Application.Abstractions.Persistence;
using HoopTacToe.Domain.Enums;
using Microsoft.Extensions.Options;

namespace HoopTacToe.Application.Accounts;

/// <summary>One ended match from the point of view of the profile's user. Answers are not part of it.</summary>
public sealed record MatchSummaryDto(
    int MatchId,
    DifficultyMode Mode,
    MatchStatus Status,
    EndReason? EndReason,
    MatchResult? Result,
    Mark Mark,
    string OpponentName,
    int RatingBefore,
    int? RatingAfter,
    DateTimeOffset StartedAt,
    DateTimeOffset? EndedAt);

/// <summary>A page of items; <paramref name="HasMore"/> tells the client whether a next page exists.</summary>
public sealed record PageDto<T>(int Page, int PageSize, bool HasMore, IReadOnlyList<T> Items);

/// <summary>A player's public profile: name and per-mode ratings with ranks (no e-mail).</summary>
public sealed record ProfileDto(string UserName, IReadOnlyList<ModeRatingDto> Ratings);

public interface IProfileService
{
    /// <summary>UC-14: ratings and ranks of any active player; null if the user does not exist or was deleted.</summary>
    Task<ProfileDto?> GetProfileAsync(string userName, CancellationToken cancellationToken = default);

    /// <summary>UC-14: a user's ended matches, newest first; null if the user does not exist or was deleted.</summary>
    Task<PageDto<MatchSummaryDto>?> GetHistoryAsync(string userName, int page, CancellationToken cancellationToken = default);
}

internal sealed class ProfileService(
    IUserAccountStore accounts,
    IMatchRepository matches,
    IRatingRepository ratings,
    IOptions<AccountOptions> options) : IProfileService
{
    /// <summary>Shown instead of the anonymized name of a deleted opponent.</summary>
    internal const string DeletedPlayerName = "Deleted player";

    public async Task<ProfileDto?> GetProfileAsync(string userName, CancellationToken cancellationToken = default)
    {
        var account = await accounts.FindByUserNameAsync(userName, cancellationToken);
        if (account is not { IsActive: true })
        {
            return null;
        }

        var userRatings = await ratings.GetForUserAsync(account.Id, cancellationToken);
        return new ProfileDto(account.UserName, userRatings
            .OrderBy(r => r.Mode)
            .Select(r => AccountService.ToDto(r.Mode, r.Points, r.Wins, r.Draws, r.Losses))
            .ToList());
    }

    public async Task<PageDto<MatchSummaryDto>?> GetHistoryAsync(string userName, int page, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(page, 1);

        var account = await accounts.FindByUserNameAsync(userName, cancellationToken);
        if (account is not { IsActive: true })
        {
            return null;
        }

        var pageSize = options.Value.HistoryPageSize;
        var rows = await matches.GetHistoryAsync(account.Id, page, pageSize + 1, cancellationToken);
        var shown = rows.Take(pageSize).ToList();

        var opponentIds = shown.SelectMany(m => m.Participants).Select(p => p.UserId).Where(id => id != account.Id).Distinct();
        var opponents = await accounts.GetByIdsAsync(opponentIds, cancellationToken);

        var items = shown.Select(m =>
        {
            var me = m.Participants.Single(p => p.UserId == account.Id);
            var opponent = m.Participants.FirstOrDefault(p => p.UserId != account.Id);
            var opponentName = opponent is not null && opponents.TryGetValue(opponent.UserId, out var o) && o.IsActive
                ? o.UserName
                : DeletedPlayerName;

            return new MatchSummaryDto(
                m.Id, m.Mode, m.Status, m.EndReason, me.Result, me.Mark, opponentName,
                me.RatingBefore, me.RatingAfter, m.StartedAt, m.EndedAt);
        }).ToList();

        return new PageDto<MatchSummaryDto>(page, pageSize, rows.Count > pageSize, items);
    }
}
