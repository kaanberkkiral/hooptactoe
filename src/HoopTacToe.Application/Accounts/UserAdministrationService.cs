using HoopTacToe.Application.Abstractions.Identity;
using HoopTacToe.Application.Abstractions.Persistence;
using HoopTacToe.Domain.Entities;
using Microsoft.Extensions.Options;

namespace HoopTacToe.Application.Accounts;

public sealed record BanRequest(string? UserName, string? Reason);

public enum BanStatus
{
    Banned,
    UserNotFound,
    OwnAccount,
    Administrator,
    ReasonTooLong,
}

public sealed record UserListItemDto(string UserName, string? Email, bool IsAdmin);

public sealed record BanDto(string UserName, string? Reason, string BannedBy, DateTimeOffset BannedAt);

/// <summary>User administration for the Admin role.</summary>
public interface IUserAdministrationService
{
    /// <summary>Active users whose name or e-mail contains <paramref name="query"/>, by name.</summary>
    Task<PageDto<UserListItemDto>> GetUsersAsync(string? query, int page, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<BanDto>> GetBansAsync(int count, CancellationToken cancellationToken = default);

    /// <summary>
    /// Ends the user's sessions and match, deletes (anonymizes) the account and refuses the e-mail address from then on.
    /// Administrators cannot be banned. Safe to repeat if it was interrupted.
    /// </summary>
    Task<BanStatus> BanAsync(int adminId, BanRequest request, CancellationToken cancellationToken = default);
}

internal sealed class UserAdministrationService(
    IUserAccountStore accounts,
    IBanRepository bans,
    BannedEmails bannedEmails,
    AccountRemover remover,
    IUserConnections connections,
    IUnitOfWork unitOfWork,
    IOptions<AccountOptions> options) : IUserAdministrationService
{
    internal const int MaxReasonLength = 200;

    public async Task<PageDto<UserListItemDto>> GetUsersAsync(string? query, int page, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(page, 1);

        var pageSize = options.Value.AdminUserPageSize;
        var rows = await accounts.SearchAsync(query?.Trim() ?? string.Empty, (page - 1) * pageSize, pageSize + 1, cancellationToken);
        return new PageDto<UserListItemDto>(page, pageSize, rows.Count > pageSize,
            rows.Take(pageSize).Select(r => new UserListItemDto(r.Account.UserName, r.Account.Email, r.IsAdmin)).ToList());
    }

    public async Task<IReadOnlyList<BanDto>> GetBansAsync(int count, CancellationToken cancellationToken = default)
    {
        var latest = await bans.GetLatestAsync(count, cancellationToken);
        var admins = await accounts.GetByIdsAsync(latest.Select(b => b.BannedByUserId), cancellationToken);
        return latest
            .Select(b => new BanDto(b.UserName, b.Reason, admins.TryGetValue(b.BannedByUserId, out var admin) ? admin.UserName : "–", b.CreatedAt))
            .ToList();
    }

    public async Task<BanStatus> BanAsync(int adminId, BanRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var reason = string.IsNullOrWhiteSpace(request.Reason) ? null : request.Reason.Trim();
        if (reason is { Length: > MaxReasonLength })
        {
            return BanStatus.ReasonTooLong;
        }

        // An account that still has its e-mail but is inactive is a ban that was interrupted: finish it.
        var account = await accounts.FindByUserNameAsync(request.UserName ?? string.Empty, cancellationToken);
        if (account is not { Email: { } email })
        {
            return BanStatus.UserNotFound;
        }

        if (account.Id == adminId)
        {
            return BanStatus.OwnAccount;
        }

        if (await accounts.IsAdminAsync(account.Id, cancellationToken))
        {
            return BanStatus.Administrator;
        }

        // First shut the user out, so that nothing new starts while the running match is being ended.
        await using (var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken))
        {
            var hash = bannedEmails.Hash(email);
            if (!await bans.ExistsAsync(hash, cancellationToken))
            {
                await bans.AddAsync(
                    new Ban { UserId = account.Id, UserName = account.UserName, EmailHash = hash, Reason = reason, BannedByUserId = adminId },
                    cancellationToken);
                await unitOfWork.SaveChangesAsync(cancellationToken);
            }

            await accounts.DeactivateAsync(account.Id, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        // Not cancelled when the administrator closes the page: the ban is already in force.
        connections.Disconnect(account.Id);
        await remover.RemoveAsync(account.Id, CancellationToken.None);
        return BanStatus.Banned;
    }
}
