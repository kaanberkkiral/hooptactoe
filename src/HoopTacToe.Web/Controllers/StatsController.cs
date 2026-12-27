using System.ComponentModel.DataAnnotations;
using HoopTacToe.Application.Accounts;
using HoopTacToe.Application.Matches;
using HoopTacToe.Application.Players;
using HoopTacToe.Domain.Enums;
using HoopTacToe.Web.Security;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace HoopTacToe.Web.Controllers;

/// <summary>UC-14 match history.</summary>
[ApiController]
[Route("api/profile")]
public sealed class ProfileController(IProfileService profiles) : ControllerBase
{
    [HttpGet("{userName}")]
    public async Task<ActionResult<ProfileDto>> Get(string userName, CancellationToken cancellationToken)
    {
        var profile = await profiles.GetProfileAsync(userName, cancellationToken);
        return profile is null ? NotFound() : profile;
    }

    [HttpGet("{userName}/matches")]
    public async Task<ActionResult<PageDto<MatchSummaryDto>>> GetMatches(
        string userName,
        [FromQuery, Range(1, int.MaxValue)] int page = 1,
        CancellationToken cancellationToken = default)
    {
        var history = await profiles.GetHistoryAsync(userName, page, cancellationToken);
        return history is null ? NotFound() : history;
    }
}

/// <summary>UC-13 leaderboard per mode (e.g. <c>/api/leaderboard/hard</c>; unknown modes are rejected by model binding).</summary>
[ApiController]
[Route("api/leaderboard")]
public sealed class LeaderboardController(ILeaderboardService leaderboard) : ControllerBase
{
    [HttpGet("{mode}")]
    public Task<LeaderboardDto> Get(
        DifficultyMode mode,
        [FromQuery, Range(1, int.MaxValue)] int page = 1,
        CancellationToken cancellationToken = default) =>
        leaderboard.GetAsync(mode, page, User.GetUserId(), cancellationToken);
}

/// <summary>UC-09 Hard mode name suggestions, only for a player in a running Hard match (PROJECT.md §7).</summary>
[ApiController]
[Route("api/players")]
public sealed class PlayersController(IPlayerSearchService search, IActiveMatchLookup matches) : ControllerBase
{
    [HttpGet("search")]
    [EnableRateLimiting(RateLimitingOptions.SearchPolicy)]
    public ActionResult<IReadOnlyList<PlayerSuggestionDto>> Search([FromQuery] string? q) =>
        matches.IsInRunningMatch(User.GetUserId(), DifficultyMode.Hard)
            ? Ok(search.Suggest(q))
            : Problem("Player search is only available during a Hard match.", statusCode: StatusCodes.Status403Forbidden);
}
