namespace HoopTacToe.Application.Abstractions.Identity;

/// <summary>A registered user as the application sees it (the Identity user type stays in Persistence).</summary>
public sealed record UserAccount(int Id, string UserName, string? Email, bool IsActive);

/// <summary>Field a registration error belongs to, so the client can show it next to that field (UC-01 3a).</summary>
public enum AccountField
{
    UserName,
    Email,
    Password,
    ConfirmPassword,
}

/// <summary>A row of the administrators' user list.</summary>
public sealed record UserListEntry(UserAccount Account, bool IsAdmin);

public sealed record AccountError(AccountField Field, string Message);

/// <summary>Result of creating a user: the new id, or the errors.</summary>
public sealed record AccountCreation(int? UserId, IReadOnlyList<AccountError> Errors)
{
    public bool Succeeded => UserId is not null;
}

/// <summary>User accounts in the Identity store (implemented with UserManager in Persistence).</summary>
public interface IUserAccountStore
{
    /// <summary>Creates a user with a hashed password; duplicate names or e-mails come back as errors.</summary>
    Task<AccountCreation> CreateAsync(string userName, string email, string password, CancellationToken cancellationToken = default);

    Task<UserAccount?> FindByIdAsync(int userId, CancellationToken cancellationToken = default);

    /// <summary>Case-insensitive lookup by user name.</summary>
    Task<UserAccount?> FindByUserNameAsync(string userName, CancellationToken cancellationToken = default);

    /// <summary>Case-insensitive lookup by e-mail address.</summary>
    Task<UserAccount?> FindByEmailAsync(string email, CancellationToken cancellationToken = default);

    /// <summary>Active users whose name or e-mail contains <paramref name="query"/> (all if empty), ordered by name.</summary>
    Task<IReadOnlyList<UserListEntry>> SearchAsync(string query, int skip, int take, CancellationToken cancellationToken = default);

    /// <summary>User names by id; deleted (anonymized) users are included with their anonymous name.</summary>
    Task<IReadOnlyDictionary<int, UserAccount>> GetByIdsAsync(IEnumerable<int> userIds, CancellationToken cancellationToken = default);

    Task<bool> IsAdminAsync(int userId, CancellationToken cancellationToken = default);

    /// <summary>Gives an active user the Admin role (server command only); false if there is no such user.</summary>
    Task<bool> MakeAdminAsync(string userName, CancellationToken cancellationToken = default);

    /// <summary>Blocks sign-in and ends the existing sessions; the data stays until <see cref="AnonymizeAsync"/>.</summary>
    Task DeactivateAsync(int userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Removes personal data (KVKK): name becomes "deleted-{id}", e-mail and password hash are cleared, the account is
    /// deactivated and locked, and existing sign-in cookies stop working. Match rows keep the user id.
    /// </summary>
    Task AnonymizeAsync(int userId, CancellationToken cancellationToken = default);
}
