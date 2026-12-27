using HoopTacToe.Application.Ratings;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace HoopTacToe.Web.Controllers;

/// <summary>Game rules the client shows (the values come from configuration, never from the client).</summary>
[ApiController]
[Route("api/rules")]
public sealed class RulesController(IOptions<RatingOptions> rating) : ControllerBase
{
    /// <summary>Points for a win, draw and loss; the same in every mode.</summary>
    [HttpGet("rating")]
    public RatingRulesDto Rating() => RatingRulesDto.From(rating.Value);
}
