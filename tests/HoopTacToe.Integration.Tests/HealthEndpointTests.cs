using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace HoopTacToe.Integration.Tests;

public class HealthEndpointTests(WebApplicationFactory<Program> factory) : IClassFixture<WebApplicationFactory<Program>>
{
    // Port 1 refuses connections immediately, so the database check fails fast without a real SQL Server.
    private const string UnreachableDatabase =
        "Server=127.0.0.1,1;Database=HoopTacToe;User Id=sa;Password=x;TrustServerCertificate=True;Connect Timeout=2";

    [Fact]
    public async Task Live_ReturnsHealthy_WithoutDatabase()
    {
        using var client = WithConnectionString(UnreachableDatabase).CreateClient();

        var response = await client.GetAsync("/health/live");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Healthy", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Health_ReportsUnhealthy_WhenDatabaseIsUnavailable()
    {
        using var client = WithConnectionString(UnreachableDatabase).CreateClient();

        var response = await client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal("Unhealthy", await response.Content.ReadAsStringAsync());
    }

    private WebApplicationFactory<Program> WithConnectionString(string connectionString) =>
        factory.WithWebHostBuilder(builder =>
            builder.UseSetting("ConnectionStrings:HoopTacToe", connectionString));
}
