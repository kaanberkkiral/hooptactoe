using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using HoopTacToe.Application.Abstractions;
using HoopTacToe.Integration.Tests.Persistence;
using HoopTacToe.Integration.Tests.TestDoubles;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;

namespace HoopTacToe.Integration.Tests.Api;

/// <summary>Forgotten password with real tokens: e-mailed link → form → new password.</summary>
[Collection(SqlServerCollection.Name)]
public class PasswordResetApiTests(SqlServerFixture fixture)
{
    private readonly ShiftedClock clock = new();

    [Fact]
    public async Task Reset_ChangesThePassword_LiftsTheLockout_AndEndsOldSessions()
    {
        await using var app = await StartAsync();
        using var old = await app.SignedInClientAsync("kaanbk");
        await using var connection = await PlayerConnection.ConnectAsync(app, old.AuthCookie!);
        var closed = new TaskCompletionSource();
        connection.Hub.Closed += _ => { closed.TrySetResult(); return Task.CompletedTask; };
        using var client = app.CreateClient();
        for (var i = 0; i < 5; i++)
        {
            await client.LoginAsync("kaanbk", "wrong-password");
        }

        Assert.Equal(HttpStatusCode.TooManyRequests, (await client.LoginAsync("kaanbk", "password1")).StatusCode); // locked

        var (userId, link) = await RequestLinkAsync(app, client);
        var form = await OpenAsync(client, userId, link);
        Assert.Equal(300, form.GetProperty("expiresInSeconds").GetInt32());
        var token = form.GetProperty("token").GetString()!;
        Assert.Equal(HttpStatusCode.NoContent, (await ResetAsync(client, userId, token, "new-password")).StatusCode);

        await closed.Task.WaitAsync(TimeSpan.FromSeconds(20));
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.LoginAsync("kaanbk", "password1")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.LoginAsync("kaanbk", "new-password")).StatusCode);

        // Neither the link nor the form works a second time.
        Assert.Equal(HttpStatusCode.Gone, (await PostAsync(client, "open", new { userId, token = link })).StatusCode);
        Assert.Equal(HttpStatusCode.Gone, (await ResetAsync(client, userId, token, "third-password")).StatusCode);
    }

    [Fact]
    public async Task Link_WorksFor300Seconds_AndTheFormGets300SecondsOfItsOwn()
    {
        await using var app = await StartAsync();
        using var registered = await app.SignedInClientAsync("kaanbk");
        using var client = app.CreateClient();
        var (userId, link) = await RequestLinkAsync(app, client);

        clock.Advance(TimeSpan.FromSeconds(290));
        var first = (await OpenAsync(client, userId, link)).GetProperty("token").GetString()!;
        clock.Advance(TimeSpan.FromSeconds(290)); // 580 s after the e-mail: the link is dead, the form still open
        Assert.Equal(HttpStatusCode.Gone, (await PostAsync(client, "open", new { userId, token = link })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await ResetAsync(client, userId, first, "new-password")).StatusCode);

        (userId, link) = await RequestLinkAsync(app, client);
        var late = (await OpenAsync(client, userId, link)).GetProperty("token").GetString()!;
        clock.Advance(TimeSpan.FromSeconds(301));
        Assert.Equal(HttpStatusCode.Gone, (await ResetAsync(client, userId, late, "too-late-now")).StatusCode);
    }

    [Fact]
    public async Task Tokens_AreBoundToTheUserAndTheStep()
    {
        await using var app = await StartAsync();
        using var one = await app.SignedInClientAsync("kaanbk");
        using var two = await app.SignedInClientAsync("mert");
        var other = await GameDataSeeder.UserIdAsync(app.Services, "mert");
        using var client = app.CreateClient();
        var (userId, link) = await RequestLinkAsync(app, client);

        Assert.Equal(HttpStatusCode.Gone, (await PostAsync(client, "open", new { userId = other, token = link })).StatusCode);
        Assert.Equal(HttpStatusCode.Gone, (await ResetAsync(client, userId, link, "new-password")).StatusCode); // a link is not a form
        foreach (var token in new[] { "", "garbage", link[..^2], null })
        {
            Assert.Equal(HttpStatusCode.Gone, (await PostAsync(client, "open", new { userId, token })).StatusCode);
            Assert.Equal(HttpStatusCode.Gone, (await ResetAsync(client, userId, token, "new-password")).StatusCode);
        }
    }

    [Fact]
    public async Task Forgot_AnswersTheSameForUnknownAddresses_AndIsRateLimited()
    {
        await using var app = await StartAsync();
        using var registered = await app.SignedInClientAsync("kaanbk");
        using var client = app.CreateClient();
        await client.RefreshAntiforgeryAsync();

        var known = await PostAsync(client, "forgot", new { email = "KaanBK@example.com" });
        var unknown = await PostAsync(client, "forgot", new { email = "nobody@example.com" });

        Assert.Equal((HttpStatusCode.Accepted, HttpStatusCode.Accepted), (known.StatusCode, unknown.StatusCode));
        Assert.Equal(await known.Content.ReadAsStringAsync(), await unknown.Content.ReadAsStringAsync());
        Assert.Equal("kaanbk@example.com", Assert.Single(app.Mails.Sent).To);

        for (var i = 0; i < 3; i++)
        {
            await PostAsync(client, "forgot", new { email = "nobody@example.com" });
        }

        Assert.Equal(HttpStatusCode.TooManyRequests, (await PostAsync(client, "forgot", new { email = "nobody@example.com" })).StatusCode);
    }

    [Fact]
    public async Task Reset_ReportsPasswordErrorsByField_AndNeedsTheAntiforgeryHeader()
    {
        await using var app = await StartAsync();
        using var registered = await app.SignedInClientAsync("kaanbk");
        using var client = app.CreateClient();
        Assert.Equal(HttpStatusCode.BadRequest, (await PostAsync(client, "forgot", new { email = "kaanbk@example.com" })).StatusCode);
        Assert.Empty(app.Mails.Sent);

        var (userId, link) = await RequestLinkAsync(app, client);
        var token = (await OpenAsync(client, userId, link)).GetProperty("token").GetString()!;
        var response = await PostAsync(client, "reset", new { userId, token, password = "short", confirmPassword = "other" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var errors = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errors");
        Assert.True(errors.TryGetProperty("password", out _) && errors.TryGetProperty("confirmPassword", out _));
        Assert.Equal(HttpStatusCode.NoContent, (await ResetAsync(client, userId, token, "new-password")).StatusCode);
    }

    private Task<ApiTestApp> StartAsync() =>
        ApiTestApp.StartAsync(fixture, testServices: services => services.AddSingleton<IClock>(clock));

    private static async Task<(int UserId, string Token)> RequestLinkAsync(ApiTestApp app, ApiClient client)
    {
        await client.RefreshAntiforgeryAsync();
        Assert.Equal(HttpStatusCode.Accepted, (await PostAsync(client, "forgot", new { email = "kaanbk@example.com" })).StatusCode);
        return app.Mails.LastLink();
    }

    private static async Task<JsonElement> OpenAsync(ApiClient client, int userId, string token)
    {
        var response = await PostAsync(client, "open", new { userId, token });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static Task<HttpResponseMessage> ResetAsync(ApiClient client, int userId, string? token, string password) =>
        PostAsync(client, "reset", new { userId, token, password, confirmPassword = password });

    private static Task<HttpResponseMessage> PostAsync(ApiClient client, string action, object body) =>
        client.Http.PostAsJsonAsync($"/api/auth/password/{action}", body);
}
