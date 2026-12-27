using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using HoopTacToe.Application.Accounts;
using HoopTacToe.Domain.Enums;
using HoopTacToe.Integration.Tests.Persistence;
using HoopTacToe.Web.Controllers;
using HoopTacToe.Web.Security;
using Microsoft.Extensions.DependencyInjection;

namespace HoopTacToe.Integration.Tests.Api;

/// <summary>Security headers, error handling and public profiles (M8).</summary>
[Collection(SqlServerCollection.Name)]
public class HardeningTests(SqlServerFixture fixture)
{
    [Theory]
    [InlineData("portrait:jamesle01.webp", "jamesle01.webp")]
    [InlineData("portrait:../appsettings.json", null)] // a stored value can never leave the portraits folder
    [InlineData("portrait:..\\secrets.webp", null)]
    [InlineData("portrait:JamesLe01.webp", null)]
    [InlineData("https://cdn.nba.com/headshots/nba/latest/1040x760/2544.png", null)]
    public void PortraitSources_OnlyNameFilesInThePortraitsFolder(string source, string? file)
    {
        var folder = Path.Combine(Path.GetTempPath(), "portraits");
        Assert.Equal(file is null ? null : Path.Combine(folder, file), MatchPhotosController.PortraitFile(source, folder));
    }

    [Fact]
    public async Task EveryResponse_CarriesTheSecurityHeaders()
    {
        await using var app = await ApiTestApp.StartAsync(fixture);
        using var client = app.CreateClient();

        foreach (var path in new[] { "/", "/js/app.js", "/api/auth/antiforgery", "/api/me", "/health/live" })
        {
            var response = await client.Http.GetAsync(path);
            Assert.Equal(SecurityHeadersMiddleware.ContentSecurityPolicy, response.Headers.GetValues("Content-Security-Policy").Single());
            Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
            Assert.Equal("DENY", response.Headers.GetValues("X-Frame-Options").Single());
            Assert.Equal("no-referrer", response.Headers.GetValues("Referrer-Policy").Single());
        }
    }

    [Fact]
    public async Task Production_DoesNotStartWithoutASecretKeyForBans()
    {
        // The key in appsettings.Development.json is public, so it must never be used in production.
        var error = await Assert.ThrowsAnyAsync<Exception>(() => ApiTestApp.StartAsync(
            fixture, new Dictionary<string, string> { ["environment"] = "Production" }));
        Assert.Contains("Accounts:BannedEmailKey", error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Production_HidesExceptionDetails_AndSendsHsts()
    {
        await using var app = await ApiTestApp.StartAsync(fixture,
            new Dictionary<string, string> { ["environment"] = "Production", ["Accounts:BannedEmailKey"] = new string('k', 32) },
            services => services.AddScoped<ILeaderboardService, BrokenLeaderboard>());
        using var client = await app.SignedInClientAsync("kaanbk");

        var response = await client.Http.GetAsync("/api/leaderboard/easy");

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("secret detail", body, StringComparison.Ordinal);
        Assert.DoesNotContain("BrokenLeaderboard", body, StringComparison.Ordinal); // no stack trace
        Assert.True(JsonDocument.Parse(body).RootElement.TryGetProperty("traceId", out _));

        // HSTS is never sent to localhost (ASP.NET Core excludes it on purpose), so ask with a real host name.
        using var site = app.CreateClient("https://hooptactoe.example");
        var hsts = await site.Http.GetAsync("/health/live");
        Assert.True(hsts.Headers.Contains("Strict-Transport-Security"));
    }

    [Fact]
    [Trait("Category", "NFR-L1")]
    public async Task PublicProfile_ShowsRatingsButNoEmail()
    {
        await using var app = await ApiTestApp.StartAsync(fixture);
        using var viewer = await app.SignedInClientAsync("viewer");
        using var _ = await app.SignedInClientAsync("mert");

        var profile = await viewer.Http.GetFromJsonAsync<JsonElement>("/api/profile/MERT");

        Assert.Equal("mert", profile.GetProperty("userName").GetString());
        Assert.Equal(3, profile.GetProperty("ratings").GetArrayLength());
        Assert.False(profile.TryGetProperty("email", out JsonElement _));
        Assert.Equal(HttpStatusCode.NotFound, (await viewer.Http.GetAsync("/api/profile/nobody")).StatusCode);
    }

    private sealed class BrokenLeaderboard : ILeaderboardService
    {
        public Task<LeaderboardDto> GetAsync(DifficultyMode mode, int page, int currentUserId, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("secret detail");
    }
}
