// Load test (ROADMAP M8, RAD NFR-P1 and NFR-P4): 2·N bot players register, sign in, join the same queue and play
// N concurrent matches to the end over SignalR. Bots pick random cells and answer randomly after 1–4 s.
// Measured: answer → result at the answering player and at the opponent, queue → match found, errors, server CPU/RAM.
//
// Usage (server running, login rate limit raised for the run):
//   $env:RateLimiting__LoginPermitLimit = '10000'; dotnet run --project src/HoopTacToe.Web
//   dotnet run --project tools/loadtest -- --url https://localhost:7154 --matches 50 --mode Medium
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;

var settings = Settings.Parse(args);
Console.WriteLine($"Load test: {settings.Matches} matches ({settings.Matches * 2} players), {settings.Mode}, {settings.Url}");

var metrics = new Metrics();
var run = DateTime.UtcNow.ToString("HHmmss", CultureInfo.InvariantCulture);
var bots = Enumerable.Range(0, settings.Matches * 2).Select(i => new Bot($"lt{run}_{i}", settings, metrics)).ToList();

var setupWatch = Stopwatch.StartNew();
await Parallel.ForEachAsync(bots, new ParallelOptions { MaxDegreeOfParallelism = 20 }, async (bot, _) => await bot.SignInAsync());
Console.WriteLine($"Signed in {bots.Count} players in {setupWatch.Elapsed.TotalSeconds:F1} s");

using var sampler = new ServerSampler(settings.ServerProcess);
var playWatch = Stopwatch.StartNew();
await Task.WhenAll(bots.Select(b => b.PlayAsync()));
playWatch.Stop();
sampler.Stop();

await Task.WhenAll(bots.Select(b => b.DisposeAsync().AsTask()));
metrics.Print(settings, playWatch.Elapsed, sampler);

internal sealed record Settings(Uri Url, int Matches, string Mode, string ServerProcess, TimeSpan Timeout)
{
    public static Settings Parse(string[] args)
    {
        string Arg(string name, string fallback)
        {
            var i = Array.IndexOf(args, name);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : fallback;
        }

        return new Settings(
            new Uri(Arg("--url", "https://localhost:7154")),
            int.Parse(Arg("--matches", "50"), CultureInfo.InvariantCulture),
            Arg("--mode", "Medium"),
            Arg("--process", "HoopTacToe.Web"),
            TimeSpan.FromMinutes(int.Parse(Arg("--timeout-minutes", "10"), CultureInfo.InvariantCulture)));
    }
}

/// <summary>One simulated player: an HTTP session (cookies, anti-forgery) and a hub connection.</summary>
internal sealed class Bot(string userName, Settings settings, Metrics metrics) : IAsyncDisposable
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private static readonly string[] TypoNames =
        ["Lebron Jmaes", "Kevin Durrant", "Shaquile O'Neil", "Kobe Brynt", "Dwyane Wde", "Chris Pual", "Carmelo Antony", "Vince Carterr"];

    private readonly CookieContainer cookies = new();
    private readonly TaskCompletionSource finished = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly Random random = new(userName.GetHashCode(StringComparison.Ordinal));
    private readonly HashSet<(int, int)> unresolved = [];
    private HttpClient? http;
    private HubConnection? hub;
    private int userId;
    private int matchId;
    private long answerSentAt;
    private int currentSeq;

    public async Task SignInAsync()
    {
        http = new HttpClient(new HttpClientHandler { CookieContainer = cookies }) { BaseAddress = settings.Url };
        await PostAsync("/api/auth/register", new { userName, email = $"{userName}@load.test", password = "password1", confirmPassword = "password1" });
        var login = await PostAsync("/api/auth/login", new { userNameOrEmail = userName, password = "password1" });
        login.EnsureSuccessStatusCode();
        userId = (await http.GetFromJsonAsync<JsonElement>("/api/me")).GetProperty("id").GetInt32();

        hub = new HubConnectionBuilder()
            .WithUrl(new Uri(settings.Url, "/hubs/match"), o => o.Cookies = cookies)
            .AddJsonProtocol(o => o.PayloadSerializerOptions.Converters.Add(new JsonStringEnumConverter()))
            .Build();
        Register(hub);
        await hub.StartAsync();
    }

    public async Task PlayAsync()
    {
        var joined = Stopwatch.GetTimestamp();
        hub!.On<JsonElement>("MatchFound", state =>
        {
            metrics.Add(metrics.MatchFound, Stopwatch.GetElapsedTime(joined));
            matchId = state.GetProperty("matchId").GetInt32();
            foreach (var cell in state.GetProperty("cells").EnumerateArray())
            {
                unresolved.Add((cell.GetProperty("row").GetInt32(), cell.GetProperty("col").GetInt32()));
            }
        });

        var result = await hub!.InvokeAsync<string>("JoinQueue", settings.Mode);
        if (result != "Queued")
        {
            metrics.Error($"JoinQueue answered {result}");
            return;
        }

        if (await Task.WhenAny(finished.Task, Task.Delay(settings.Timeout)) != finished.Task)
        {
            metrics.Error("match did not finish in time");
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (hub is not null)
        {
            await hub.DisposeAsync();
        }

        http?.Dispose();
    }

    private void Register(HubConnection connection)
    {
        connection.On<int, int, DateTimeOffset>("PickRequested", (picker, seq, deadline) =>
        {
            if (picker == userId)
            {
                _ = Later(random.Next(300, 1500), () =>
                {
                    var (row, col) = Pick();
                    return connection.InvokeAsync<bool>("PickCell", matchId, seq, row, col);
                });
            }
        });

        connection.On<JsonElement>("QuestionOpened", question =>
        {
            var seq = question.GetProperty("questionSeq").GetInt32();
            currentSeq = seq;
            var options = question.GetProperty("options");
            // Hard: names with typos, so every answer is compared with every player (the expensive path, NFR-P3).
            var answer = settings.Mode == "Hard"
                ? TypoNames[random.Next(TypoNames.Length)]
                : options[random.Next(options.GetArrayLength())].GetProperty("key").GetString();
            _ = Later(random.Next(1000, 4000), async () =>
            {
                Interlocked.Exchange(ref answerSentAt, Stopwatch.GetTimestamp());
                metrics.Shared[(matchId, seq, userName)] = Stopwatch.GetTimestamp();
                await connection.InvokeAsync<bool>("SubmitAnswer", matchId, seq, answer);
            });
        });

        connection.On<string>("AnswerRejected", _ => OwnResult());
        connection.On<JsonElement>("CellClaimed", cell =>
        {
            Resolved(cell);
            if (cell.GetProperty("claimedByUserName").GetString() == userName)
            {
                OwnResult();
            }
            else if (metrics.Shared.TryGetValue((matchId, currentSeq, cell.GetProperty("claimedByUserName").GetString()!), out var sentAt))
            {
                metrics.Add(metrics.OpponentResult, Stopwatch.GetElapsedTime(sentAt));
            }
        });
        connection.On<JsonElement>("CellNeutral", Resolved);
        connection.On<JsonElement>("MatchFinished", result =>
        {
            metrics.Finished(result.GetProperty("status").GetString() ?? "?", result.GetProperty("endReason").ToString());
            finished.TrySetResult();
        });
        connection.Closed += error =>
        {
            if (error is not null)
            {
                metrics.Error($"connection closed: {error.Message}");
            }

            return Task.CompletedTask;
        };
    }

    private void OwnResult()
    {
        var sentAt = Interlocked.Exchange(ref answerSentAt, 0);
        if (sentAt != 0)
        {
            metrics.Add(metrics.OwnResult, Stopwatch.GetElapsedTime(sentAt));
        }
    }

    private void Resolved(JsonElement cell)
    {
        lock (unresolved)
        {
            unresolved.Remove((cell.GetProperty("row").GetInt32(), cell.GetProperty("col").GetInt32()));
        }
    }

    private (int, int) Pick()
    {
        lock (unresolved)
        {
            return unresolved.Count == 0 ? (0, 0) : unresolved.ElementAt(random.Next(unresolved.Count));
        }
    }

    private async Task Later(int milliseconds, Func<Task> action)
    {
        try
        {
            await Task.Delay(milliseconds);
            await action();
        }
#pragma warning disable CA1031 // A failed call is a measured error, not a crash.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            metrics.Error(ex.GetType().Name + ": " + ex.Message);
        }
    }

    private async Task<HttpResponseMessage> PostAsync(string path, object body)
    {
        var token = await http!.GetFromJsonAsync<JsonElement>("/api/auth/antiforgery", Json);
        using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(body) };
        request.Headers.Add(token.GetProperty("headerName").GetString()!, token.GetProperty("token").GetString());
        return await http!.SendAsync(request);
    }
}

internal sealed class Metrics
{
    public ConcurrentBag<double> MatchFound { get; } = [];

    public ConcurrentBag<double> OwnResult { get; } = [];

    public ConcurrentBag<double> OpponentResult { get; } = [];

    /// <summary>When each player sent the answer to a question, so the opponent's receive time can be measured.</summary>
    public ConcurrentDictionary<(int MatchId, int Seq, string UserName), long> Shared { get; } = new();

    private readonly ConcurrentDictionary<string, int> errors = new();
    private readonly ConcurrentDictionary<string, int> endings = new();

    public void Add(ConcurrentBag<double> bag, TimeSpan time) => bag.Add(time.TotalMilliseconds);

    public void Error(string message) => errors.AddOrUpdate(message, 1, (_, n) => n + 1);

    public void Finished(string status, string reason) => endings.AddOrUpdate($"{status}/{reason}", 1, (_, n) => n + 1);

    public void Print(Settings settings, TimeSpan duration, ServerSampler sampler)
    {
        static string Stats(ConcurrentBag<double> bag)
        {
            if (bag.IsEmpty)
            {
                return "no samples";
            }

            var sorted = bag.Order().ToList();
            double P(int p) => sorted[Math.Min(sorted.Count - 1, (int)Math.Ceiling(p / 100.0 * sorted.Count) - 1)];
            return FormattableString.Invariant($"n={sorted.Count}, median {P(50):F1} ms, p95 {P(95):F1} ms, p99 {P(99):F1} ms, max {sorted[^1]:F1} ms");
        }

        Console.WriteLine();
        Console.WriteLine($"== {settings.Matches} concurrent {settings.Mode} matches, {duration.TotalSeconds:F0} s");
        Console.WriteLine($"Matches ended (per player): {string.Join(", ", endings.Select(e => $"{e.Key} {e.Value}"))}");
        Console.WriteLine($"Queue → MatchFound:            {Stats(MatchFound)}");
        Console.WriteLine($"Answer → result (answerer):    {Stats(OwnResult)}");
        Console.WriteLine($"Answer → result (opponent):    {Stats(OpponentResult)}");
        Console.WriteLine($"Server: {sampler.Summary}");
        Console.WriteLine(errors.IsEmpty ? "Errors: none" : "Errors: " + string.Join("; ", errors.Select(e => $"{e.Key} ×{e.Value}")));
    }
}

/// <summary>Samples the server process (same machine) once a second: CPU % of all cores and working set.</summary>
internal sealed class ServerSampler : IDisposable
{
    private readonly Timer? timer;
    private readonly List<(double Cpu, double MemoryMb)> samples = [];
    private readonly Process? process;
    private TimeSpan lastCpu;
    private DateTime lastTime;

    public ServerSampler(string processName)
    {
        process = Process.GetProcessesByName(processName).FirstOrDefault();
        if (process is null)
        {
            return;
        }

        lastCpu = process.TotalProcessorTime;
        lastTime = DateTime.UtcNow;
        timer = new Timer(_ => Sample(), null, 1000, 1000);
    }

    public string Summary => samples.Count == 0
        ? "process not found (run the server on this machine to sample it)"
        : FormattableString.Invariant(
            $"CPU avg {samples.Average(s => s.Cpu):F1} %, peak {samples.Max(s => s.Cpu):F1} % (of {Environment.ProcessorCount} cores); RAM peak {samples.Max(s => s.MemoryMb):F0} MB");

    public void Stop() => timer?.Change(Timeout.Infinite, Timeout.Infinite);

    public void Dispose()
    {
        timer?.Dispose();
        process?.Dispose();
    }

    private void Sample()
    {
        lock (samples)
        {
            var server = process!;
            server.Refresh();
            var now = DateTime.UtcNow;
            var cpu = (server.TotalProcessorTime - lastCpu).TotalMilliseconds / (now - lastTime).TotalMilliseconds / Environment.ProcessorCount * 100;
            (lastCpu, lastTime) = (server.TotalProcessorTime, now);
            samples.Add((cpu, server.WorkingSet64 / 1024.0 / 1024.0));
        }
    }
}
