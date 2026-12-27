using HoopTacToe.Application.Abstractions.Identity;
using HoopTacToe.Application.Accounts;
using HoopTacToe.Persistence.Identity;
using HoopTacToe.Web.Security;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace HoopTacToe.Web.Controllers;

public sealed record LoginRequest(string? UserNameOrEmail, string? Password);

public sealed record AntiforgeryTokenDto(string HeaderName, string Token);

/// <summary>UC-01 – UC-03. State-changing calls need the anti-forgery header (see <see cref="GetAntiforgeryToken"/>).</summary>
[ApiController]
[Route("api/auth")]
public sealed class AuthController(
    IAccountService accounts,
    UserManager<AppUser> userManager,
    SignInManager<AppUser> signInManager,
    IAntiforgery antiforgery) : ControllerBase
{
    private const string InvalidCredentials = "Invalid user name or password.";

    /// <summary>
    /// Issues the anti-forgery cookie and the token to send as <c>X-XSRF-TOKEN</c>. The token is bound to the user,
    /// so the client asks again after login and logout.
    /// </summary>
    [HttpGet("antiforgery")]
    [AllowAnonymous]
    public AntiforgeryTokenDto GetAntiforgeryToken()
    {
        var tokens = antiforgery.GetAndStoreTokens(HttpContext);
        return new AntiforgeryTokenDto(SecurityServiceCollectionExtensions.AntiforgeryHeaderName, tokens.RequestToken!);
    }

    [HttpPost("register")]
    [AllowAnonymous]
    public async Task<IActionResult> Register(RegisterRequest request, CancellationToken cancellationToken)
    {
        var result = await accounts.RegisterAsync(request, cancellationToken);
        if (!result.Succeeded)
        {
            foreach (var error in result.Errors)
            {
                ModelState.AddModelError(FieldName(error.Field), error.Message);
            }

            return ValidationProblem(ModelState);
        }

        return Created("/api/me", new { id = result.UserId });
    }

    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitingOptions.LoginPolicy)]
    public async Task<IActionResult> Login(LoginRequest request)
    {
        var name = request.UserNameOrEmail?.Trim() ?? string.Empty;
        var user = name.Contains('@', StringComparison.Ordinal)
            ? await userManager.FindByEmailAsync(name)
            : await userManager.FindByNameAsync(name);

        if (user is not { IsActive: true } || string.IsNullOrEmpty(request.Password))
        {
            return Problem(InvalidCredentials, statusCode: StatusCodes.Status401Unauthorized);
        }

        var check = await signInManager.CheckPasswordSignInAsync(user, request.Password, lockoutOnFailure: true);
        if (check.IsLockedOut)
        {
            return Problem("Too many failed attempts. Try again in a few minutes.", statusCode: StatusCodes.Status429TooManyRequests);
        }

        if (!check.Succeeded)
        {
            return Problem(InvalidCredentials, statusCode: StatusCodes.Status401Unauthorized);
        }

        await signInManager.SignInAsync(user, isPersistent: false);
        return NoContent();
    }

    [HttpPost("logout")]
    public async Task<IActionResult> Logout()
    {
        await signInManager.SignOutAsync();
        return NoContent();
    }

    internal static string FieldName(AccountField field) => field switch
    {
        AccountField.UserName => "userName",
        AccountField.Email => "email",
        AccountField.Password => "password",
        AccountField.ConfirmPassword => "confirmPassword",
        _ => throw new ArgumentOutOfRangeException(nameof(field), field, null),
    };
}
