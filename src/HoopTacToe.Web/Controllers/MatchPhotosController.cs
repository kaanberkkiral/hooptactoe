using System.Text.RegularExpressions;
using HoopTacToe.Application.Matches;
using HoopTacToe.Web.Security;
using Microsoft.AspNetCore.Mvc;

namespace HoopTacToe.Web.Controllers;

/// <summary>
/// Easy mode grid photos through the server. The real address names the player (Commons file names) or carries
/// the NBA.com id, so clients only get <c>/api/match-photos/{match}/{row}/{col}</c> and only participants of the
/// running match can load it. Sources are either a web address (NBA CDN headshots) or <c>portrait:{file}</c>: a
/// portrait cropped from a Commons photo by tools/crop_portrait_photos.py, stored in the Portraits folder of the
/// web project (not in wwwroot, so it is never served as a static file).
/// </summary>
[ApiController]
[Route("api/match-photos")]
public sealed partial class MatchPhotosController(IMatchRegistry matches, IHttpClientFactory httpClients, IWebHostEnvironment environment)
    : ControllerBase
{
    public const string HttpClientName = "photos";
    public const string PortraitsFolder = "Portraits";
    private const string PortraitPrefix = "portrait:";

    [HttpGet("{matchId:int}/{row:int}/{col:int}")]
    public async Task<IActionResult> Get(int matchId, int row, int col, CancellationToken cancellationToken)
    {
        if (matches.GetPhotoSource(User.GetUserId(), matchId, row, col) is not { } source)
        {
            return NotFound();
        }

        if (source.StartsWith(PortraitPrefix, StringComparison.Ordinal))
        {
            var file = PortraitFile(source, Path.Combine(environment.ContentRootPath, PortraitsFolder));
            if (file is null || !System.IO.File.Exists(file))
            {
                return StatusCode(StatusCodes.Status502BadGateway);
            }

            Response.Headers.CacheControl = "private, max-age=3600";
            return PhysicalFile(file, "image/webp");
        }

        // Without internet (or when the photo host is down) the client shows a "photo unavailable" placeholder.
        try
        {
            using var upstream = await httpClients.CreateClient(HttpClientName).GetAsync(source, cancellationToken);
            if (!upstream.IsSuccessStatusCode)
            {
                return StatusCode(StatusCodes.Status502BadGateway);
            }

            var bytes = await upstream.Content.ReadAsByteArrayAsync(cancellationToken);
            Response.Headers.CacheControl = "private, max-age=3600";
            return File(bytes, upstream.Content.Headers.ContentType?.MediaType ?? "image/jpeg");
        }
        catch (Exception ex) when (ex is HttpRequestException || (ex is TaskCanceledException && !cancellationToken.IsCancellationRequested))
        {
            return StatusCode(StatusCodes.Status502BadGateway);
        }
    }

    /// <summary>
    /// The file of a <c>portrait:{name}.webp</c> source inside <paramref name="folder"/>; null for anything else,
    /// so a stored value can never point outside the folder.
    /// </summary>
    public static string? PortraitFile(string source, string folder)
    {
        var match = PortraitSource().Match(source);
        return match.Success ? Path.Combine(folder, match.Groups[1].Value) : null;
    }

    [GeneratedRegex(@"^portrait:([a-z0-9]{3,16}\.webp)$")]
    private static partial Regex PortraitSource();
}
