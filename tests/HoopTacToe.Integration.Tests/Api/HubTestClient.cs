using System.Collections.Concurrent;
using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;

namespace HoopTacToe.Integration.Tests.Api;

/// <summary>A SignalR client over the test server that queues every received message by name.</summary>
internal sealed class PlayerConnection : IAsyncDisposable
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(20);

    private static readonly string[] Messages =
    [
        "QueueStatus", "MatchFound", "CoinFlip", "QuestionOpened", "AnswerRejected", "PenaltyStarted",
        "CellClaimed", "CellNeutral", "OpponentDisconnected", "StateSync", "MatchFinished",
    ];

    private readonly ConcurrentDictionary<string, BlockingQueue> received = new();

    private PlayerConnection(HubConnection hub) => Hub = hub;

    public HubConnection Hub { get; }

    public static async Task<PlayerConnection> ConnectAsync(ApiTestApp app, string cookie)
    {
        var hub = new HubConnectionBuilder()
            .WithUrl(new Uri("https://localhost/hubs/match"), options =>
            {
                options.HttpMessageHandlerFactory = _ => app.Server.CreateHandler();
                options.Transports = HttpTransportType.LongPolling;
                options.Headers["Cookie"] = cookie;
            })
            .AddJsonProtocol(o => o.PayloadSerializerOptions.Converters.Add(new JsonStringEnumConverter()))
            .Build();

        var connection = new PlayerConnection(hub);
        foreach (var name in Messages)
        {
            hub.On<JsonElement>(name, payload => connection.Queue(name).Add(payload));
        }

        hub.On<int, int, DateTimeOffset>("PickRequested", (picker, seq, deadline) =>
            connection.Queue("PickRequested").Add(JsonSerializer.SerializeToElement(new { pickerUserId = picker, questionSeq = seq, deadline })));
        foreach (var name in new[] { "PlayersUnlocked", "OpponentReconnected" }) // no arguments
        {
            hub.On(name, () => connection.Queue(name).Add(default));
        }

        await hub.StartAsync();
        return connection;
    }

    public Task<JsonElement> NextAsync(string name) => Queue(name).TakeAsync(Timeout);

    public async ValueTask DisposeAsync() => await Hub.DisposeAsync();

    private BlockingQueue Queue(string name) => received.GetOrAdd(name, _ => new BlockingQueue());
}

internal sealed class FakeImageServer : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
        Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("fake-image", System.Text.Encoding.UTF8, "image/png"),
        });
}

internal sealed class BlockingQueue
{
    private readonly System.Threading.Channels.Channel<JsonElement> channel = System.Threading.Channels.Channel.CreateUnbounded<JsonElement>();

    public void Add(JsonElement item) => channel.Writer.TryWrite(item);

    public async Task<JsonElement> TakeAsync(TimeSpan timeout) => await channel.Reader.ReadAsync().AsTask().WaitAsync(timeout);
}
