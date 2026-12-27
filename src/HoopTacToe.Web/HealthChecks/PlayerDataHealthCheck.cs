using HoopTacToe.Application.Players;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace HoopTacToe.Web.HealthChecks;

/// <summary>Unhealthy until the in-memory player index holds data (SDD Table 11: "player data loaded").</summary>
internal sealed class PlayerDataHealthCheck(IPlayerIndexProvider indexProvider) : IHealthCheck
{
    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        var index = indexProvider.Current;

        return Task.FromResult(index.IsLoaded
            ? HealthCheckResult.Healthy($"{index.Players.Count} players, {index.Pairs.Count} franchise pairs")
            : HealthCheckResult.Unhealthy("No player data loaded; run the import (see README)."));
    }
}
