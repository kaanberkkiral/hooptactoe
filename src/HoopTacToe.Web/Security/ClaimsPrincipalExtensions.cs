using System.Security.Claims;

namespace HoopTacToe.Web.Security;

public static class ClaimsPrincipalExtensions
{
    /// <summary>The signed-in user's id, taken from the authentication cookie (never from request parameters).</summary>
    public static int GetUserId(this ClaimsPrincipal principal) =>
        int.Parse(principal.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? throw new InvalidOperationException("The user is not signed in."), System.Globalization.CultureInfo.InvariantCulture);
}
