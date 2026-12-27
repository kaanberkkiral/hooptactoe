using HoopTacToe.Application.Abstractions.Identity;
using HoopTacToe.Application.Security;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace HoopTacToe.Persistence.Identity;

internal sealed class UserAccountStore(HoopTacToeDbContext db, UserManager<AppUser> userManager) : IUserAccountStore
{
    public async Task<AccountCreation> CreateAsync(string userName, string email, string password, CancellationToken cancellationToken = default)
    {
        var user = new AppUser { UserName = userName, Email = email };
        var result = await userManager.CreateAsync(user, password);

        return result.Succeeded
            ? new AccountCreation(user.Id, [])
            : new AccountCreation(null, result.Errors.Select(ToAccountError).ToList());
    }

    public async Task<UserAccount?> FindByIdAsync(int userId, CancellationToken cancellationToken = default)
    {
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId, cancellationToken);
        return user is null ? null : ToAccount(user);
    }

    public async Task<UserAccount?> FindByUserNameAsync(string userName, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(userName);

        var normalized = userManager.NormalizeName(userName.Trim());
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.NormalizedUserName == normalized, cancellationToken);
        return user is null ? null : ToAccount(user);
    }

    public async Task<UserAccount?> FindByEmailAsync(string email, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(email);

        var normalized = userManager.NormalizeEmail(email.Trim());
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.NormalizedEmail == normalized, cancellationToken);
        return user is null ? null : ToAccount(user);
    }

    public async Task<IReadOnlyList<UserListEntry>> SearchAsync(string query, int skip, int take, CancellationToken cancellationToken = default)
    {
        var normalized = userManager.NormalizeName(query) ?? string.Empty;
        var rows = await db.Users
            .AsNoTracking()
            .Where(u => u.IsActive && (u.NormalizedUserName!.Contains(normalized) || u.NormalizedEmail!.Contains(normalized)))
            .OrderBy(u => u.NormalizedUserName)
            .Skip(skip)
            .Take(take)
            .Select(u => new
            {
                User = u,
                IsAdmin = db.UserRoles.Any(ur => ur.UserId == u.Id && db.Roles.Any(r => r.Id == ur.RoleId && r.Name == Roles.Admin)),
            })
            .ToListAsync(cancellationToken);
        return rows.Select(r => new UserListEntry(ToAccount(r.User), r.IsAdmin)).ToList();
    }

    public async Task<IReadOnlyDictionary<int, UserAccount>> GetByIdsAsync(IEnumerable<int> userIds, CancellationToken cancellationToken = default)
    {
        var ids = userIds.Distinct().ToList();
        return await db.Users
            .AsNoTracking()
            .Where(u => ids.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, ToAccount, cancellationToken);
    }

    public async Task<bool> IsAdminAsync(int userId, CancellationToken cancellationToken = default)
    {
        var user = await userManager.FindByIdAsync(userId.ToString(System.Globalization.CultureInfo.InvariantCulture));
        return user is { IsActive: true } && await userManager.IsInRoleAsync(user, Roles.Admin);
    }

    public async Task<bool> MakeAdminAsync(string userName, CancellationToken cancellationToken = default)
    {
        var user = await userManager.FindByNameAsync(userName);
        if (user is not { IsActive: true })
        {
            return false;
        }

        if (!await userManager.IsInRoleAsync(user, Roles.Admin))
        {
            var result = await userManager.AddToRoleAsync(user, Roles.Admin);
            if (!result.Succeeded)
            {
                throw new InvalidOperationException(string.Join(" ", result.Errors.Select(e => e.Description)));
            }

            await userManager.UpdateSecurityStampAsync(user); // signed-in sessions pick up the role
        }

        return true;
    }

    public async Task DeactivateAsync(int userId, CancellationToken cancellationToken = default)
    {
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == userId, cancellationToken)
            ?? throw new InvalidOperationException($"User {userId} does not exist.");

        Block(user);
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task AnonymizeAsync(int userId, CancellationToken cancellationToken = default)
    {
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == userId, cancellationToken)
            ?? throw new InvalidOperationException($"User {userId} does not exist.");

        // Written directly: UserManager.UpdateAsync would reject the missing e-mail (RequireUniqueEmail).
        user.UserName = $"deleted-{user.Id}";
        user.NormalizedUserName = userManager.NormalizeName(user.UserName);
        user.Email = null;
        user.NormalizedEmail = null;
        user.EmailConfirmed = false;
        user.PasswordHash = null;
        user.PhoneNumber = null;
        Block(user);

        await db.SaveChangesAsync(cancellationToken);
    }

    private static void Block(AppUser user)
    {
        user.IsActive = false;
        user.LockoutEnabled = true;
        user.LockoutEnd = DateTimeOffset.MaxValue;
        user.SecurityStamp = Guid.NewGuid().ToString("N"); // invalidates existing sign-in cookies and reset links
        user.ConcurrencyStamp = Guid.NewGuid().ToString();
    }

    private static UserAccount ToAccount(AppUser user) => new(user.Id, user.UserName!, user.Email, user.IsActive);

    private static AccountError ToAccountError(IdentityError error)
    {
        var field = error.Code switch
        {
            nameof(IdentityErrorDescriber.DuplicateUserName) or nameof(IdentityErrorDescriber.InvalidUserName) => AccountField.UserName,
            nameof(IdentityErrorDescriber.DuplicateEmail) or nameof(IdentityErrorDescriber.InvalidEmail) => AccountField.Email,
            _ => AccountField.Password,
        };

        return new AccountError(field, error.Description);
    }
}
