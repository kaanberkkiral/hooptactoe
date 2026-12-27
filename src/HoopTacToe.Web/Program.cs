using HoopTacToe.Application;
using HoopTacToe.Application.Abstractions.Data;
using HoopTacToe.Application.Abstractions.Identity;
using HoopTacToe.Application.Demo;
using HoopTacToe.Infrastructure;
using HoopTacToe.Persistence;
using System.Text.Json.Serialization;
using HoopTacToe.Application.Matches;
using HoopTacToe.Application.Players;
using HoopTacToe.Application.Sync;
using HoopTacToe.Domain.Enums;
using HoopTacToe.Infrastructure.NbaData;
using HoopTacToe.Web.Controllers;
using HoopTacToe.Web.HealthChecks;
using HoopTacToe.Web.Hubs;
using HoopTacToe.Web.Security;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.SignalR;

var builder = WebApplication.CreateBuilder(args);

builder.Services
    .AddApplication(builder.Configuration)
    .AddInfrastructure(builder.Configuration)
    .AddPersistence(builder.Configuration)
    .AddWebSecurity(builder.Configuration);

// Every state-changing call needs the anti-forgery header; enums travel as names ("Easy", "Win").
builder.Services
    .AddControllers(options => options.Filters.Add<ValidateAntiforgeryFilter>())
    .AddJsonOptions(options => options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddProblemDetails();

builder.Services
    .AddSignalR(options => options.AddFilter<HubRateLimitFilter>())
    .AddJsonProtocol(options => options.PayloadSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddSingleton<HubRateLimitFilter>();
builder.Services.AddSingleton<ConnectionTracker>();
builder.Services.AddSingleton<IUserConnections>(sp => sp.GetRequiredService<ConnectionTracker>());
builder.Services.AddSingleton<IMatchNotifier, SignalRMatchNotifier>();

// Photo proxy for Easy grids (Wikimedia asks clients to identify themselves).
builder.Services.AddHttpClient(MatchPhotosController.HttpClientName, client =>
{
    client.Timeout = TimeSpan.FromSeconds(10);
    client.DefaultRequestHeaders.UserAgent.ParseAdd("HoopTacToe/1.0 (graduation project; https://github.com/kaanberkkiral/hooptactoe)");
});

// The connection string is resolved lazily so tests and deployments can override configuration.
builder.Services.AddHealthChecks()
    .AddSqlServer(
        sp => sp.GetRequiredService<IConfiguration>().GetConnectionString(ConnectionStringNames.Default)
            ?? throw new InvalidOperationException(
                $"Connection string '{ConnectionStringNames.Default}' is not configured."),
        name: "sqlserver",
        tags: ["db"],
        timeout: TimeSpan.FromSeconds(5))
    .AddCheck<PlayerDataHealthCheck>("playerdata", tags: ["data"]);

var app = builder.Build();

// One-off commands (run from the repository root):
//   dotnet run --project src/HoopTacToe.Web -- import data/raw        import or re-import the dataset
//   dotnet run --project src/HoopTacToe.Web -- make-admin <userName>   give a registered user the Admin role
//   dotnet run --project src/HoopTacToe.Web -- check-balldontlie       show BALLDONTLIE's current team of a few players
//   dotnet run --project src/HoopTacToe.Web -- sync                    run the current-season sync once
//   dotnet run --project src/HoopTacToe.Web -- seed-demo               add the demo users and their match history
switch (args)
{
    case ["import", var folder, ..]:
        await using (var scope = app.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<IDatasetImporter>().ImportAsync(folder);
        }

        return;
    case ["make-admin", var userName, ..]:
        Console.WriteLine(await NbaDataCommands.MakeAdminAsync(app.Services, userName)
            ? $"{userName} is an administrator now."
            : $"No active user named {userName}.");
        return;
    case ["check-balldontlie", ..]:
        await NbaDataCommands.CheckBallDontLieAsync(app.Services, Console.Out);
        return;
    case ["sync", ..]:
        await app.Services.GetRequiredService<IPlayerIndexProvider>().ReloadAsync();
        var result = await app.Services.GetRequiredService<IDataSyncService>().SynchronizeAsync(SyncTrigger.Manual);
        Console.WriteLine(result is null ? "A sync is already running." : $"Sync {result.Status}: {result.PlayersUpdated} players updated, {result.StintsAdded} stints added. {result.Error}");
        return;
    case ["seed-demo", ..]:
        await app.Services.GetRequiredService<IPlayerIndexProvider>().ReloadAsync();
        var seeded = await app.Services.GetRequiredService<IDemoSeedService>().SeedAsync();
        Console.WriteLine(seeded.Status == DemoSeedStatus.AlreadySeeded
            ? $"The {seeded.Users} demo users already exist; nothing changed."
            : $"Seeded {seeded.Users} demo users and {seeded.Matches} finished matches.");
        return;
}

// Unexpected errors become a ProblemDetails with a trace id; stack traces only in Development.
app.UseExceptionHandler();
app.UseStatusCodePages();
if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
}

app.UseMiddleware<SecurityHeadersMiddleware>();
app.UseHttpsRedirection();

// The web client (wwwroot) is public; its API calls and the hub need a signed-in user.
// File names carry no version, so browsers must revalidate (ETag) to pick up a new client after a deploy.
app.UseDefaultFiles();
app.UseStaticFiles(new StaticFileOptions
{
    OnPrepareResponse = context => context.Context.Response.Headers.CacheControl = "no-cache",
});
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();

app.MapControllers();
app.MapHub<MatchHub>("/hubs/match");

// /health reports every check (database, player data); /health/live only says the process is up.
app.MapHealthChecks("/health").AllowAnonymous();
app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false }).AllowAnonymous();

await app.RunAsync();

public partial class Program;
