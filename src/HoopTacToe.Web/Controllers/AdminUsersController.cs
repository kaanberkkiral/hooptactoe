using System.ComponentModel.DataAnnotations;
using HoopTacToe.Application.Accounts;
using HoopTacToe.Application.Security;
using HoopTacToe.Web.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HoopTacToe.Web.Controllers;

/// <summary>User administration: find users, ban an account and list the bans.</summary>
[ApiController]
[Route("api/admin")]
[Authorize(Roles = Roles.Admin)]
public sealed class AdminUsersController(IUserAdministrationService users) : ControllerBase
{
    [HttpGet("users")]
    public Task<PageDto<UserListItemDto>> GetUsers(
        [FromQuery, StringLength(256)] string? q, [FromQuery, Range(1, 10_000)] int page = 1, CancellationToken cancellationToken = default) =>
        users.GetUsersAsync(q, page, cancellationToken);

    [HttpGet("bans")]
    public Task<IReadOnlyList<BanDto>> GetBans([FromQuery, Range(1, 100)] int count = 20, CancellationToken cancellationToken = default) =>
        users.GetBansAsync(count, cancellationToken);

    /// <summary>Bans and deletes the account; its e-mail address can never register again.</summary>
    [HttpPost("bans")]
    public async Task<IActionResult> Ban(BanRequest request, CancellationToken cancellationToken) =>
        await users.BanAsync(User.GetUserId(), request, cancellationToken) switch
        {
            BanStatus.Banned => NoContent(),
            BanStatus.UserNotFound => Problem("There is no active user with this name.", statusCode: StatusCodes.Status404NotFound),
            BanStatus.OwnAccount => Problem("You cannot ban your own account.", statusCode: StatusCodes.Status409Conflict),
            BanStatus.Administrator => Problem("Administrators cannot be banned.", statusCode: StatusCodes.Status409Conflict),
            _ => Problem("The reason is too long (200 characters at most).", statusCode: StatusCodes.Status400BadRequest),
        };
}
