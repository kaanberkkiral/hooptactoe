using System.Net;
using System.Net.Http.Json;
using HoopTacToe.Application.Abstractions.Email;
using HoopTacToe.Integration.Tests.Persistence;
using HoopTacToe.Integration.Tests.TestDoubles;
using HoopTacToe.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace HoopTacToe.Integration.Tests.Api;

/// <summary>The real web app on a fresh, migrated SQL Server database (one per test).</summary>
public sealed class ApiTestApp : IAsyncDisposable
{
    private readonly WebApplicationFactory<Program> factory;

    private readonly string connectionString;

    private ApiTestApp(WebApplicationFactory<Program> factory, string connectionString)
    {
        this.factory = factory;
        this.connectionString = connectionString;
    }

    public IServiceProvider Services => factory.Services;

    /// <summary>E-mails the app wanted to send. Tests never reach a mail server, even if the developer configured one.</summary>
    public RecordingEmailSender Mails => Services.GetRequiredService<RecordingEmailSender>();

    /// <summary>The in-memory server, e.g. for SignalR clients (<c>Server.CreateHandler()</c>).</summary>
    public TestServer Server => factory.Server;

    /// <summary>
    /// The app on a real Kestrel server (HTTPS with the development certificate on a free 127.0.0.1 port), for a real browser.
    /// </summary>
    public static async Task<(ApiTestApp App, Uri Url)> StartKestrelAsync(
        SqlServerFixture fixture,
        IDictionary<string, string>? settings = null,
        Action<IServiceCollection>? testServices = null)
    {
        var app = Create(fixture.NewConnectionString(), settings, testServices);
        app.factory.UseKestrel(options => options.Listen(IPAddress.Loopback, 0, listen => listen.UseHttps()));
        app.factory.StartServer();
        await using (var scope = app.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<HoopTacToeDbContext>().Database.MigrateAsync();
        }

        var address = app.Services.GetRequiredService<Microsoft.AspNetCore.Hosting.Server.IServer>()
            .Features.Get<Microsoft.AspNetCore.Hosting.Server.Features.IServerAddressesFeature>()!.Addresses.First();
        return (app, new Uri(address));
    }

    public static async Task<ApiTestApp> StartAsync(
        SqlServerFixture fixture,
        IDictionary<string, string>? settings = null,
        Action<IServiceCollection>? testServices = null)
    {
        var app = Create(fixture.NewConnectionString(), settings, testServices);
        await using (var scope = app.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<HoopTacToeDbContext>().Database.MigrateAsync();
        }

        return app;
    }

    /// <summary>A new app instance on the same database, like a server restart.</summary>
    public static Task<ApiTestApp> RestartAsync(ApiTestApp app)
    {
        var restarted = Create(app.connectionString, null, null);
        _ = restarted.Services; // starts the host, including the start-up recovery
        return Task.FromResult(restarted);
    }

    private static ApiTestApp Create(string connectionString, IDictionary<string, string>? settings, Action<IServiceCollection>? testServices)
    {
#pragma warning disable CA2000 // owned and disposed by ApiTestApp
        var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
#pragma warning restore CA2000
        {
            builder.UseSetting("ConnectionStrings:HoopTacToe", connectionString);
            foreach (var (key, value) in settings ?? new Dictionary<string, string>())
            {
                builder.UseSetting(key, value);
            }

            builder.ConfigureTestServices(services =>
            {
                services.AddSingleton<RecordingEmailSender>();
                services.AddSingleton<IEmailSender>(sp => sp.GetRequiredService<RecordingEmailSender>());
                testServices?.Invoke(services);
            });
        });

        return new ApiTestApp(factory, connectionString);
    }

    /// <summary>A browser-like client: HTTPS (the cookies are Secure) and a cookie jar.</summary>
    public ApiClient CreateClient(string baseAddress = "https://localhost") =>
        new(factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri(baseAddress), AllowAutoRedirect = false }));

    /// <summary>Registers and signs in a new user; the returned client holds the session.</summary>
    public async Task<ApiClient> SignedInClientAsync(string userName, string password = "password1")
    {
        var client = CreateClient();
        var registered = await client.RegisterAsync(userName, password);
        Assert.True(registered.IsSuccessStatusCode, await registered.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.NoContent, (await client.LoginAsync(userName, password)).StatusCode);
        return client;
    }

    public ValueTask DisposeAsync() => factory.DisposeAsync();
}

/// <summary>Sends the anti-forgery header like the web client and refreshes it after login and logout.</summary>
public sealed class ApiClient(HttpClient http) : IDisposable
{
    public HttpClient Http { get; } = http;

    /// <summary>The <c>Cookie</c> header value of the session after the last successful login (for SignalR clients).</summary>
    public string? AuthCookie { get; private set; }

    public async Task RefreshAntiforgeryAsync()
    {
        var token = await Http.GetFromJsonAsync<TokenDto>("/api/auth/antiforgery");
        Http.DefaultRequestHeaders.Remove(token!.HeaderName);
        Http.DefaultRequestHeaders.Add(token.HeaderName, token.Token);
    }

    public async Task<HttpResponseMessage> RegisterAsync(string userName, string password = "password1", string? email = null, string? confirm = null)
    {
        await RefreshAntiforgeryAsync();
        return await Http.PostAsJsonAsync("/api/auth/register", new
        {
            userName,
            email = email ?? $"{userName}@example.com",
            password,
            confirmPassword = confirm ?? password,
        });
    }

    public async Task<HttpResponseMessage> LoginAsync(string userNameOrEmail, string password)
    {
        await RefreshAntiforgeryAsync();
        var response = await Http.PostAsJsonAsync("/api/auth/login", new { userNameOrEmail, password });
        if (response.Headers.TryGetValues("Set-Cookie", out var cookies)
            && cookies.FirstOrDefault(c => c.StartsWith("HoopTacToe.Auth=", StringComparison.Ordinal)) is { } cookie)
        {
            AuthCookie = cookie.Split(';')[0];
        }

        await RefreshAntiforgeryAsync(); // the token is bound to the signed-in user
        return response;
    }

    public async Task<HttpResponseMessage> LogoutAsync()
    {
        var response = await Http.PostAsync("/api/auth/logout", null);
        await RefreshAntiforgeryAsync();
        return response;
    }

    public void Dispose() => Http.Dispose();

    private sealed record TokenDto(string HeaderName, string Token);
}
