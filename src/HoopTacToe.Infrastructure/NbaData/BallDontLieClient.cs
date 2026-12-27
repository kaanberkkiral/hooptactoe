using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Serialization;
using HoopTacToe.Application.Abstractions;
using HoopTacToe.Application.Abstractions.Data;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace HoopTacToe.Infrastructure.NbaData;

/// <summary>BALLDONTLIE settings (section <c>BallDontLie</c>; the key comes from user-secrets or an environment variable).</summary>
public sealed class BallDontLieOptions
{
    public const string SectionName = "BallDontLie";

    public Uri BaseUrl { get; set; } = new("https://api.balldontlie.io/v1/");

    /// <summary>Never committed: <c>dotnet user-secrets set "BallDontLie:ApiKey" …</c> or <c>BallDontLie__ApiKey</c>.</summary>
    public string? ApiKey { get; set; }

    /// <summary>Free tier: 5 requests per minute.</summary>
    public int RequestsPerMinute { get; set; } = 5;

    public int PageSize { get; set; } = 100;

    /// <summary>Retries after a rate-limit or server error before the sync gives up (RAD UC-15 1a).</summary>
    public int MaxRetries { get; set; } = 3;
}

/// <summary>One BALLDONTLIE player (only the fields the sync uses).</summary>
public sealed record BallDontLiePlayer(
    [property: JsonPropertyName("id")] int Id,
    [property: JsonPropertyName("first_name")] string FirstName,
    [property: JsonPropertyName("last_name")] string LastName,
    [property: JsonPropertyName("draft_year")] int? DraftYear,
    [property: JsonPropertyName("team")] BallDontLieTeam? Team);

public sealed record BallDontLieTeam([property: JsonPropertyName("abbreviation")] string? Abbreviation);

/// <summary>
/// BALLDONTLIE "Get All Players" (free tier), cursor-paged. Requests are spaced to stay under the per-minute limit;
/// 429 and 5xx answers are retried with growing waits, then the call fails and the sync keeps the old data.
/// The free tier has no "active players" list, so <see cref="SourceRoster.CurrentRosterOnly"/> is false.
/// </summary>
internal sealed partial class BallDontLieClient(HttpClient http, IClock clock, IOptions<BallDontLieOptions> options, ILogger<BallDontLieClient> logger)
    : INbaDataProvider
{
    public const string Source = "bdl";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private DateTimeOffset nextRequestAt = DateTimeOffset.MinValue;

    public async Task<SourceRoster> GetPlayersAsync(CancellationToken cancellationToken = default)
    {
        var players = new List<SourcePlayer>();
        int? cursor = null;
        do
        {
            var path = $"players?per_page={options.Value.PageSize}" + (cursor is null ? "" : $"&cursor={cursor.Value.ToString(CultureInfo.InvariantCulture)}");
            var page = await GetAsync<Page<BallDontLiePlayer>>(path, cancellationToken);
            players.AddRange(page.Data.Select(ToSource));
            cursor = page.Meta?.NextCursor;
            LogPage(players.Count);
        }
        while (cursor is not null);

        return new SourceRoster(Source, CurrentRosterOnly: false, players);
    }

    /// <summary>Name search, for the key check command.</summary>
    public async Task<IReadOnlyList<BallDontLiePlayer>> SearchAsync(string name, CancellationToken cancellationToken = default) =>
        (await GetAsync<Page<BallDontLiePlayer>>($"players?per_page=10&search={Uri.EscapeDataString(name)}", cancellationToken)).Data;

    private static SourcePlayer ToSource(BallDontLiePlayer p) =>
        new(p.Id.ToString(CultureInfo.InvariantCulture), p.FirstName, p.LastName, p.Team?.Abbreviation, null, p.DraftYear);

    private async Task<T> GetAsync<T>(string path, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        if (string.IsNullOrWhiteSpace(settings.ApiKey))
        {
            throw new InvalidOperationException("BallDontLie:ApiKey is not configured (user-secrets or BallDontLie__ApiKey).");
        }

        for (var attempt = 0; ; attempt++)
        {
            await WaitForSlotAsync(cancellationToken);
            using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(settings.BaseUrl, path));
            request.Headers.TryAddWithoutValidation("Authorization", settings.ApiKey);
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

            HttpResponseMessage? response = null;
            try
            {
                response = await http.SendAsync(request, cancellationToken);
                if (response.IsSuccessStatusCode)
                {
                    await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
                    return await JsonSerializer.DeserializeAsync<T>(stream, Json, cancellationToken)
                        ?? throw new InvalidDataException($"Empty answer from BALLDONTLIE for {path}.");
                }

                if (response.StatusCode is not (HttpStatusCode.TooManyRequests or >= HttpStatusCode.InternalServerError))
                {
                    throw new HttpRequestException($"BALLDONTLIE answered {(int)response.StatusCode} for {path}.", null, response.StatusCode);
                }

                if (attempt >= settings.MaxRetries)
                {
                    throw new HttpRequestException($"BALLDONTLIE still answers {(int)response.StatusCode} after {settings.MaxRetries} retries.", null, response.StatusCode);
                }

                var wait = response.Headers.RetryAfter?.Delta ?? TimeSpan.FromSeconds(60.0 / settings.RequestsPerMinute * Math.Pow(2, attempt));
                LogRetry((int)response.StatusCode, wait.TotalSeconds, attempt + 1);
                await clock.Delay(wait, cancellationToken);
            }
            finally
            {
                response?.Dispose();
            }
        }
    }

    /// <summary>Keeps at least 60 / RequestsPerMinute seconds between two requests.</summary>
    private async Task WaitForSlotAsync(CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        if (nextRequestAt > now)
        {
            await clock.Delay(nextRequestAt - now, cancellationToken);
        }

        nextRequestAt = clock.UtcNow.AddSeconds(60.0 / options.Value.RequestsPerMinute);
    }

    private sealed record Page<TItem>(
        [property: JsonPropertyName("data")] IReadOnlyList<TItem> Data,
        [property: JsonPropertyName("meta")] PageMeta? Meta);

    private sealed record PageMeta([property: JsonPropertyName("next_cursor")] int? NextCursor);

    [LoggerMessage(Level = LogLevel.Debug, Message = "BALLDONTLIE: {Count} players read")]
    private partial void LogPage(int count);

    [LoggerMessage(Level = LogLevel.Warning, Message = "BALLDONTLIE answered {Status}; retry {Attempt} in {Seconds} s")]
    private partial void LogRetry(int status, double seconds, int attempt);
}
