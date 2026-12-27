using Microsoft.AspNetCore.Identity;

namespace HoopTacToe.Persistence.Identity;

/// <summary>
/// Registered user. Lives in Persistence (not Domain) because it extends the ASP.NET Core Identity user;
/// domain entities refer to it only by <c>UserId</c>.
/// </summary>
public class AppUser : IdentityUser<int>
{
    public bool IsActive { get; set; } = true;
}
