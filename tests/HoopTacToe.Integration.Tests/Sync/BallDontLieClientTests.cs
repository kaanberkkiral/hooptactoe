using System.Net;
using HoopTacToe.Infrastructure.Hosting;
using HoopTacToe.Infrastructure.NbaData;
using HoopTacToe.Integration.Tests.TestDoubles;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace HoopTacToe.Integration.Tests.Sync;

[Trait("Category", "NFR-E1")]
[Trait("Category", "NFR-E3")]
public class BallDontLieClientTests
{
    [Fact]
    public async Task ReadsEveryPage_SendsTheKey_AndSpacesRequests()
    {
        var server = new FakeServer(
            Ok("""{"data":[{"id":1,"first_name":"Kevin","last_name":"Durant","draft_year":2007,"team":{"abbreviation":"HOU"}}],"meta":{"next_cursor":1}}"""),
            Ok("""{"data":[{"id":2,"first_name":"Free","last_name":"Agent","draft_year":null,"team":null}],"meta":{"next_cursor":null}}"""));
        var clock = new FakeClock();
        var start = clock.UtcNow;

        var roster = await Client(server, clock).GetPlayersAsync();

        Assert.Equal(("bdl", false), (roster.Source, roster.CurrentRosterOnly));
        Assert.Equal([("1", "HOU", 2007), ("2", null, null)], roster.Players.Select(p => (p.SourceId, p.TeamAbbreviation, p.DraftYear)));
        Assert.Equal(["/v1/players?per_page=100", "/v1/players?per_page=100&cursor=1"], server.Requests.Select(r => r.PathAndQuery));
        Assert.All(server.Requests, r => Assert.Equal("test-key", r.Authorization));
        Assert.True(clock.UtcNow - start >= TimeSpan.FromSeconds(12)); // 5 per minute
    }

    [Fact]
    public async Task RateLimitAndServerErrors_AreRetried()
    {
        var server = new FakeServer(
            Status(HttpStatusCode.TooManyRequests),
            Status(HttpStatusCode.ServiceUnavailable),
            Ok("""{"data":[],"meta":{"next_cursor":null}}"""));

        var roster = await Client(server, new FakeClock()).GetPlayersAsync();

        Assert.Empty(roster.Players);
        Assert.Equal(3, server.Requests.Count);
    }

    [Fact]
    [Trait("Category", "NFR-R4")]
    public async Task GivesUp_AfterThreeRetries()
    {
        var server = new FakeServer(Enumerable.Range(0, 10).Select(_ => Status(HttpStatusCode.TooManyRequests)).ToArray());

        await Assert.ThrowsAsync<HttpRequestException>(() => Client(server, new FakeClock()).GetPlayersAsync());
        Assert.Equal(4, server.Requests.Count);
    }

    [Fact]
    public async Task OtherErrors_AndAMissingKey_FailAtOnce()
    {
        var unauthorized = new FakeServer(Status(HttpStatusCode.Unauthorized));
        await Assert.ThrowsAsync<HttpRequestException>(() => Client(unauthorized, new FakeClock()).GetPlayersAsync());
        Assert.Single(unauthorized.Requests);

        var noKey = Client(new FakeServer(), new FakeClock(), key: null);
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => noKey.GetPlayersAsync());
        Assert.Contains("BallDontLie:ApiKey", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("2026-10-27T05:00:00Z", "06:00", "2026-10-27T06:00:00Z")]
    [InlineData("2026-10-27T06:00:00Z", "06:00", "2026-10-28T06:00:00Z")]
    [InlineData("2026-10-27T23:30:00Z", "00:00", "2026-10-28T00:00:00Z")]
    public void DailySync_RunsAtTheNextConfiguredTime(string now, string at, string expected)
    {
        Assert.Equal(DateTimeOffset.Parse(expected, System.Globalization.CultureInfo.InvariantCulture),
            DataSyncHostedService.NextRun(DateTimeOffset.Parse(now, System.Globalization.CultureInfo.InvariantCulture), at));
    }

    private static BallDontLieClient Client(FakeServer server, FakeClock clock, string? key = "test-key") =>
        new(new HttpClient(server), clock, Options.Create(new BallDontLieOptions { ApiKey = key }), NullLogger<BallDontLieClient>.Instance);

    private static HttpResponseMessage Ok(string json) =>
        new(HttpStatusCode.OK) { Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json") };

    private static HttpResponseMessage Status(HttpStatusCode status) => new(status);

    private sealed class FakeServer(params HttpResponseMessage[] responses) : HttpMessageHandler
    {
        private readonly Queue<HttpResponseMessage> queue = new(responses);

        public List<(string PathAndQuery, string? Authorization)> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add((request.RequestUri!.PathAndQuery, request.Headers.TryGetValues("Authorization", out var v) ? v.Single() : null));
            return Task.FromResult(queue.Count > 0 ? queue.Dequeue() : new HttpResponseMessage(HttpStatusCode.InternalServerError));
        }
    }
}
