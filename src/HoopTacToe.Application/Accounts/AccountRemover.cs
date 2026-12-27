using HoopTacToe.Application.Abstractions;
using HoopTacToe.Application.Abstractions.Identity;
using HoopTacToe.Application.Abstractions.Persistence;
using HoopTacToe.Application.Matches;

namespace HoopTacToe.Application.Accounts;

/// <summary>
/// Removes an account, whether its owner deletes it or an administrator bans it. A running match is forfeited and saved
/// first: without the ratings its result could not be stored, and the opponent would lose the win.
/// </summary>
internal sealed class AccountRemover(
    IUserAccountStore accounts,
    IRatingRepository ratings,
    IUnitOfWork unitOfWork,
    IMatchmakingService matchmaking,
    IMatchRegistry matches,
    IClock clock)
{
    private static readonly TimeSpan StartPoll = TimeSpan.FromMilliseconds(50);

    public async Task RemoveAsync(int userId, CancellationToken cancellationToken = default)
    {
        matchmaking.Cancel(userId);
        while (matchmaking.IsStarting(userId))
        {
            await clock.Delay(StartPoll, cancellationToken);
        }

        await matches.ForfeitAsync(userId, cancellationToken);

        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        await ratings.DeleteForUserAsync(userId, cancellationToken);
        await accounts.AnonymizeAsync(userId, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }
}
