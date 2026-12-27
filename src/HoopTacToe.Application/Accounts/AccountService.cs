using System.Net.Mail;
using System.Text.RegularExpressions;
using HoopTacToe.Application.Abstractions.Identity;
using HoopTacToe.Application.Abstractions.Persistence;
using HoopTacToe.Application.Matches;
using HoopTacToe.Application.Ratings;
using HoopTacToe.Domain.Enums;
using HoopTacToe.Domain.Rules;
using Microsoft.Extensions.Options;

namespace HoopTacToe.Application.Accounts;

public sealed record RegisterRequest(string? UserName, string? Email, string? Password, string? ConfirmPassword);

/// <summary>Rating of one mode with its rank, as shown on the main menu and profile.</summary>
public sealed record ModeRatingDto(DifficultyMode Mode, int Points, int Wins, int Draws, int Losses, string Rank, int Stars);

/// <summary>The signed-in user; <paramref name="ActiveMatchId"/> is set while a match is running (rejoin after reload).</summary>
public sealed record MeDto(int Id, string UserName, string? Email, IReadOnlyList<ModeRatingDto> Ratings, int? ActiveMatchId, bool IsAdmin);

public interface IAccountService
{
    /// <summary>UC-01: validates the input, creates the user and one rating per mode in one transaction.</summary>
    Task<AccountCreation> RegisterAsync(RegisterRequest request, CancellationToken cancellationToken = default);

    /// <summary>The signed-in user's profile and ratings, or null if the account no longer exists.</summary>
    Task<MeDto?> GetMeAsync(int userId, CancellationToken cancellationToken = default);

    /// <summary>Anonymizes the account and deletes its ratings; match history stays with an anonymous name.</summary>
    Task DeleteAsync(int userId, CancellationToken cancellationToken = default);

    /// <summary>False for a deleted or banned account (its cookie can outlive it by up to a minute).</summary>
    Task<bool> IsActiveAsync(int userId, CancellationToken cancellationToken = default);
}

internal sealed partial class AccountService(
    IUserAccountStore accounts,
    IRatingRepository ratings,
    IRatingService ratingService,
    IUnitOfWork unitOfWork,
    IActiveMatchLookup matches,
    BannedEmails bannedEmails,
    AccountRemover remover,
    IOptions<AccountOptions> options) : IAccountService
{
    /// <summary>Prefix of anonymized accounts; new users cannot take it.</summary>
    internal const string DeletedPrefix = "deleted-";

    public async Task<AccountCreation> RegisterAsync(RegisterRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var errors = Validate(request);
        if (errors.Count > 0)
        {
            return new AccountCreation(null, errors);
        }

        if (await bannedEmails.IsBannedAsync(request.Email!, cancellationToken))
        {
            return new AccountCreation(null, [new(AccountField.Email, "This e-mail address cannot be used.")]);
        }

        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);

        var created = await accounts.CreateAsync(request.UserName!.Trim(), request.Email!.Trim(), request.Password!, cancellationToken);
        if (!created.Succeeded)
        {
            await transaction.RollbackAsync(cancellationToken);
            return created;
        }

        await ratings.CreateForUserAsync(created.UserId!.Value, ratingService.StartPoints, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return created;
    }

    public async Task<MeDto?> GetMeAsync(int userId, CancellationToken cancellationToken = default)
    {
        var account = await accounts.FindByIdAsync(userId, cancellationToken);
        if (account is not { IsActive: true })
        {
            return null;
        }

        var userRatings = await ratings.GetForUserAsync(userId, cancellationToken);
        var dtos = userRatings
            .OrderBy(r => r.Mode)
            .Select(r => ToDto(r.Mode, r.Points, r.Wins, r.Draws, r.Losses))
            .ToList();

        return new MeDto(account.Id, account.UserName, account.Email, dtos, matches.GetMatchId(userId),
            await accounts.IsAdminAsync(userId, cancellationToken));
    }

    public Task DeleteAsync(int userId, CancellationToken cancellationToken = default) => remover.RemoveAsync(userId, cancellationToken);

    public async Task<bool> IsActiveAsync(int userId, CancellationToken cancellationToken = default) =>
        await accounts.FindByIdAsync(userId, cancellationToken) is { IsActive: true };

    internal static ModeRatingDto ToDto(DifficultyMode mode, int points, int wins, int draws, int losses)
    {
        var rank = RankTable.GetRank(points);
        return new ModeRatingDto(mode, points, wins, draws, losses, rank.Name, rank.Stars);
    }

    private List<AccountError> Validate(RegisterRequest request)
    {
        var settings = options.Value;
        var errors = new List<AccountError>();

        var userName = request.UserName?.Trim() ?? string.Empty;
        if (userName.Length < settings.UserNameMinLength || userName.Length > settings.UserNameMaxLength)
        {
            errors.Add(new(AccountField.UserName, $"User name must be {settings.UserNameMinLength}–{settings.UserNameMaxLength} characters."));
        }
        else if (!UserNamePattern().IsMatch(userName))
        {
            errors.Add(new(AccountField.UserName, "User name may contain only letters, digits, '_', '.' and '-'."));
        }
        else if (userName.StartsWith(DeletedPrefix, StringComparison.OrdinalIgnoreCase))
        {
            errors.Add(new(AccountField.UserName, "This user name is not available."));
        }

        var email = request.Email?.Trim() ?? string.Empty;
        if (!MailAddress.TryCreate(email, out var address) || address.Address != email || !email.Contains('.', StringComparison.Ordinal))
        {
            errors.Add(new(AccountField.Email, "Enter a valid e-mail address."));
        }

        errors.AddRange(PasswordRules.Validate(request.Password, request.ConfirmPassword, settings));
        return errors;
    }

    [GeneratedRegex("^[A-Za-z0-9_.-]+$")]
    private static partial Regex UserNamePattern();
}
