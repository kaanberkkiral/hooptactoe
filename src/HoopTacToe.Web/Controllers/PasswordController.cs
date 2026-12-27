using HoopTacToe.Application.Accounts;
using HoopTacToe.Web.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace HoopTacToe.Web.Controllers;

public sealed record ForgotPasswordRequest(string? Email);

public sealed record OpenResetLinkRequest(int UserId, string? Token);

/// <summary>Forgotten password: e-mail a link, open its form, save the new password.</summary>
[ApiController]
[AllowAnonymous]
[Route("api/auth/password")]
public sealed class PasswordController(IPasswordResetService passwords) : ControllerBase
{
    private const string LinkExpired = "This link is invalid or has expired. Ask for a new one.";

    /// <summary>Always 202, so the answer does not reveal who has an account.</summary>
    [HttpPost("forgot")]
    [EnableRateLimiting(RateLimitingOptions.PasswordResetPolicy)]
    public async Task<IActionResult> Forgot(ForgotPasswordRequest request, CancellationToken cancellationToken)
    {
        return Accepted(await passwords.RequestAsync(request.Email, cancellationToken));
    }

    /// <summary>Exchanges the token of the e-mailed link for the token of the form; 410 if the link is too old.</summary>
    [HttpPost("open")]
    public async Task<ActionResult<PasswordResetFormDto>> Open(OpenResetLinkRequest request, CancellationToken cancellationToken) =>
        await passwords.OpenAsync(request.UserId, request.Token, cancellationToken) is { } form
            ? form
            : Problem(LinkExpired, statusCode: StatusCodes.Status410Gone);

    [HttpPost("reset")]
    public async Task<IActionResult> Reset(ResetPasswordRequest request, CancellationToken cancellationToken)
    {
        var result = await passwords.ResetAsync(request, cancellationToken);
        if (result.LinkExpired)
        {
            return Problem(LinkExpired, statusCode: StatusCodes.Status410Gone);
        }

        foreach (var error in result.Errors)
        {
            ModelState.AddModelError(AuthController.FieldName(error.Field), error.Message);
        }

        return result.Succeeded ? NoContent() : ValidationProblem(ModelState);
    }
}
