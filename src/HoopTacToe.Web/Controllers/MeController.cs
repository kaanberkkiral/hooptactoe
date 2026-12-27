using HoopTacToe.Application.Accounts;
using HoopTacToe.Persistence.Identity;
using HoopTacToe.Web.Security;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace HoopTacToe.Web.Controllers;

/// <summary>The signed-in user's own account.</summary>
[ApiController]
[Route("api/me")]
public sealed class MeController(IAccountService accounts, SignInManager<AppUser> signInManager) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<MeDto>> Get(CancellationToken cancellationToken)
    {
        var me = await accounts.GetMeAsync(User.GetUserId(), cancellationToken);
        if (me is null)
        {
            await signInManager.SignOutAsync();
            return NotFound();
        }

        return me;
    }

    /// <summary>Deletes (anonymizes) the account and signs out.</summary>
    [HttpDelete]
    public async Task<IActionResult> Delete(CancellationToken cancellationToken)
    {
        await accounts.DeleteAsync(User.GetUserId(), cancellationToken);
        await signInManager.SignOutAsync();
        return NoContent();
    }
}
