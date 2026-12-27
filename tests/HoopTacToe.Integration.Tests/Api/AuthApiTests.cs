using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using HoopTacToe.Integration.Tests.Persistence;

namespace HoopTacToe.Integration.Tests.Api;

[Collection(SqlServerCollection.Name)]
public class AuthApiTests(SqlServerFixture fixture)
{
    [Fact]
    [Trait("Category", "NFR-E2")]
    public async Task Register_Login_Me_Logout()
    {
        await using var app = await ApiTestApp.StartAsync(fixture);
        using var client = app.CreateClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.Http.GetAsync("/api/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await client.RegisterAsync("kaanbk")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.Http.GetAsync("/api/me")).StatusCode); // registering does not sign in

        Assert.Equal(HttpStatusCode.NoContent, (await client.LoginAsync("kaanbk", "password1")).StatusCode);
        var me = await client.Http.GetFromJsonAsync<JsonElement>("/api/me");
        Assert.Equal("kaanbk", me.GetProperty("userName").GetString());
        var ratings = me.GetProperty("ratings").EnumerateArray().ToList();
        Assert.Equal(["Easy", "Medium", "Hard"], ratings.Select(r => r.GetProperty("mode").GetString()));
        Assert.All(ratings, r => Assert.Equal((800, "Rookie", 1), (r.GetProperty("points").GetInt32(), r.GetProperty("rank").GetString(), r.GetProperty("stars").GetInt32())));

        Assert.Equal(HttpStatusCode.NoContent, (await client.LogoutAsync()).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.Http.GetAsync("/api/me")).StatusCode);
    }

    [Fact]
    public async Task AuthCookie_IsHttpOnlySecureAndStrict()
    {
        await using var app = await ApiTestApp.StartAsync(fixture);
        using var client = app.CreateClient();
        await client.RegisterAsync("kaanbk");
        await client.RefreshAntiforgeryAsync();

        var response = await client.Http.PostAsJsonAsync("/api/auth/login", new { userNameOrEmail = "kaanbk", password = "password1" });

        var cookie = response.Headers.GetValues("Set-Cookie").Single(c => c.StartsWith("HoopTacToe.Auth=", StringComparison.Ordinal));
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("secure", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=strict", cookie, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task StateChangingCalls_NeedTheAntiforgeryHeader()
    {
        await using var app = await ApiTestApp.StartAsync(fixture);
        using var client = app.CreateClient();

        var response = await client.Http.PostAsJsonAsync("/api/auth/register", new
        {
            userName = "kaanbk", email = "kaan@example.com", password = "password1", confirmPassword = "password1",
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Register_ReturnsFieldErrors_ForDuplicates()
    {
        await using var app = await ApiTestApp.StartAsync(fixture);
        using var client = app.CreateClient();
        await client.RegisterAsync("kaanbk", email: "kaan@example.com");

        var sameName = await client.RegisterAsync("KAANBK", email: "other@example.com");
        var sameEmail = await client.RegisterAsync("other", email: "KAAN@example.com");
        var invalid = await client.RegisterAsync("x", "short", "bad", "different");

        Assert.Equal(["userName"], await ErrorFieldsAsync(sameName));
        Assert.Equal(["email"], await ErrorFieldsAsync(sameEmail));
        Assert.Equal(["confirmPassword", "email", "password", "userName"], await ErrorFieldsAsync(invalid));
    }

    [Fact]
    public async Task Login_WithEmail_AndAGenericErrorForWrongCredentials()
    {
        await using var app = await ApiTestApp.StartAsync(fixture);
        using var client = app.CreateClient();
        await client.RegisterAsync("kaanbk", email: "kaan@example.com");

        var unknownUser = await client.LoginAsync("nobody", "password1");
        var wrongPassword = await client.LoginAsync("kaanbk", "wrong-password");

        Assert.Equal(HttpStatusCode.Unauthorized, unknownUser.StatusCode);
        Assert.Equal(await DetailAsync(unknownUser), await DetailAsync(wrongPassword)); // does not reveal which field is wrong
        Assert.Equal(HttpStatusCode.NoContent, (await client.LoginAsync("kaan@example.com", "password1")).StatusCode);
    }

    [Fact]
    public async Task FiveWrongPasswords_LockTheAccount()
    {
        await using var app = await ApiTestApp.StartAsync(fixture);
        using var client = app.CreateClient();
        await client.RegisterAsync("kaanbk");

        for (var i = 0; i < 4; i++)
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await client.LoginAsync("kaanbk", "wrong-password")).StatusCode);
        }

        Assert.Equal(HttpStatusCode.TooManyRequests, (await client.LoginAsync("kaanbk", "wrong-password")).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await client.LoginAsync("kaanbk", "password1")).StatusCode);
    }

    [Fact]
    public async Task Login_IsRateLimitedPerClient()
    {
        await using var app = await ApiTestApp.StartAsync(fixture, new Dictionary<string, string> { ["RateLimiting:LoginPermitLimit"] = "2" });
        using var client = app.CreateClient();

        await client.LoginAsync("a", "password1");
        await client.LoginAsync("b", "password1");

        Assert.Equal(HttpStatusCode.TooManyRequests, (await client.LoginAsync("c", "password1")).StatusCode);
    }

    [Fact]
    [Trait("Category", "NFR-L1")]
    public async Task DeleteAccount_SignsOutAndBlocksLogin()
    {
        await using var app = await ApiTestApp.StartAsync(fixture);
        using var client = await app.SignedInClientAsync("kaanbk");

        Assert.Equal(HttpStatusCode.NoContent, (await client.Http.DeleteAsync("/api/me")).StatusCode);

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.Http.GetAsync("/api/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.LoginAsync("kaanbk", "password1")).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await client.RegisterAsync("kaanbk")).StatusCode); // the name is free again
    }

    private static async Task<string[]> ErrorFieldsAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        return problem.GetProperty("errors").EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal).ToArray();
    }

    private static async Task<string?> DetailAsync(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("detail").GetString();
}
