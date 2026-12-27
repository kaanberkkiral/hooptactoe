using System.Net;
using System.Text.Json;
using HoopTacToe.Application.Matches;
using HoopTacToe.Domain.Enums;
using HoopTacToe.Integration.Tests.Persistence;
using HoopTacToe.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace HoopTacToe.Integration.Tests.Api;

/// <summary>RAD non-functional requirements that need the running app: fairness, configuration, privacy and access.</summary>
[Collection(SqlServerCollection.Name)]
public class NonFunctionalTests(SqlServerFixture fixture)
{
    private static readonly Dictionary<string, string> FastTimers = new()
    {
        ["Game:CountdownSeconds"] = "0",
        ["Game:CoinFlipSeconds"] = "0",
    };

    [Fact]
    [Trait("Category", "NFR-R2")]
    [Trait("Category", "NFR-R1")]
    public async Task OpenQuestions_NeverCarryTheAnswer()
    {
        await using var app = await ApiTestApp.StartAsync(fixture, FastTimers);
        await GameDataSeeder.SeedAsync(app.Services);
        var (state, question) = await OpenFirstQuestionAsync(app, DifficultyMode.Hard);

        // The board and the question name no player: Hard mode has no options, and nothing marks a correct answer.
        var sent = state.GetRawText() + question.GetRawText();
        Assert.Equal(0, question.GetProperty("options").GetArrayLength());
        Assert.All(state.GetProperty("cells").EnumerateArray(), c => Assert.Equal(JsonValueKind.Null, c.GetProperty("answer").ValueKind));
        foreach (var leak in new[] { "isCorrect", "targetPlayerId", "playerId", "Pair Player", "Star Of" })
        {
            Assert.DoesNotContain(leak, sent, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    [Trait("Category", "NFR-S3")]
    public async Task TimesAndOptionCounts_ComeFromConfiguration()
    {
        var settings = new Dictionary<string, string>(FastTimers)
        {
            ["Game:Medium:AnswerSeconds"] = "7",
            ["Game:Medium:OptionCount"] = "3",
        };
        await using var app = await ApiTestApp.StartAsync(fixture, settings);
        await GameDataSeeder.SeedAsync(app.Services);

        var (state, question) = await OpenFirstQuestionAsync(app, DifficultyMode.Medium);

        Assert.Equal(7, state.GetProperty("timings").GetProperty("answerSeconds").GetInt32());
        Assert.Equal(3, question.GetProperty("options").GetArrayLength());
        var left = question.GetProperty("deadline").GetDateTimeOffset() - DateTimeOffset.UtcNow;
        Assert.InRange(left.TotalSeconds, 5, 7.5);
    }

    [Fact]
    [Trait("Category", "NFR-L1")]
    public async Task OnlyUserNameEmailAndAPasswordHash_AreStored()
    {
        await using var app = await ApiTestApp.StartAsync(fixture);
        using var _ = await app.SignedInClientAsync("privacy", "secret-pass-1");

        await using var scope = app.Services.CreateAsyncScope();
        var user = await scope.ServiceProvider.GetRequiredService<HoopTacToeDbContext>().Users.SingleAsync(u => u.UserName == "privacy");

        Assert.Equal("privacy@example.com", user.Email);
        Assert.False(string.IsNullOrEmpty(user.PasswordHash));
        Assert.DoesNotContain("secret-pass-1", user.PasswordHash, StringComparison.Ordinal);
        Assert.Null(user.PhoneNumber);
    }

    [Fact]
    [Trait("Category", "NFR-L1")]
    [Trait("Category", "NFR-E2")]
    public async Task OnlySignInRegistrationAndHealth_AreOpenWithoutSigningIn()
    {
        await using var app = await ApiTestApp.StartAsync(fixture);

        // Every endpoint needs a signed-in user (fallback policy) unless it says [AllowAnonymous].
        var open = app.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>()
            .Where(e => e.Metadata.GetMetadata<IAllowAnonymous>() is not null)
            .Select(e => e.RoutePattern.RawText!.TrimStart('/'))
            .Order()
            .ToArray();
        Assert.Equal(
            [
                "api/auth/antiforgery", "api/auth/login", "api/auth/password/forgot", "api/auth/password/open", "api/auth/password/reset",
                "api/auth/register", "health", "health/live",
            ], open);

        using var anonymous = app.CreateClient();
        foreach (var path in new[] { "/api/me", "/api/leaderboard/easy", "/api/profile/someone", "/api/admin/sync-logs", "/api/admin/users", "/api/admin/bans", "/api/players/search?q=le", "/api/rules/rating" })
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.Http.GetAsync(path)).StatusCode);
        }
    }

    /// <summary>Two players start a match in <paramref name="mode"/>; returns what one of them sees when the first question opens.</summary>
    private static async Task<(JsonElement State, JsonElement Question)> OpenFirstQuestionAsync(ApiTestApp app, DifficultyMode mode)
    {
        using var alphaApi = await app.SignedInClientAsync("alpha");
        using var bravoApi = await app.SignedInClientAsync("bravo");
        var alphaId = await GameDataSeeder.UserIdAsync(app.Services, "alpha");
        await using var alpha = await PlayerConnection.ConnectAsync(app, alphaApi.AuthCookie!);
        await using var bravo = await PlayerConnection.ConnectAsync(app, bravoApi.AuthCookie!);

        await alpha.Hub.InvokeAsync<JoinQueueResult>("JoinQueue", mode);
        await bravo.Hub.InvokeAsync<JoinQueueResult>("JoinQueue", mode);
        var state = await alpha.NextAsync("MatchFound");
        var matchId = state.GetProperty("matchId").GetInt32();

        var pick = await alpha.NextAsync("PickRequested");
        var picker = pick.GetProperty("pickerUserId").GetInt32() == alphaId ? alpha : bravo;
        Assert.True(await picker.Hub.InvokeAsync<bool>("PickCell", matchId, pick.GetProperty("questionSeq").GetInt32(), 1, 1));
        return (state, await alpha.NextAsync("QuestionOpened"));
    }
}
