using HoopTacToe.Application.Abstractions.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace HoopTacToe.Application.Players;

/// <summary>Holds the current <see cref="PlayerIndex"/>; a reload swaps the whole snapshot atomically.</summary>
public interface IPlayerIndexProvider
{
    PlayerIndex Current { get; }

    Task<PlayerIndex> ReloadAsync(CancellationToken cancellationToken = default);
}

/// <summary>Singleton; repositories are scoped, so each reload uses its own scope.</summary>
internal sealed class PlayerIndexProvider(IServiceScopeFactory scopeFactory) : IPlayerIndexProvider
{
    private PlayerIndex current = PlayerIndex.Empty;

    public PlayerIndex Current => Volatile.Read(ref current);

    public async Task<PlayerIndex> ReloadAsync(CancellationToken cancellationToken = default)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var teams = scope.ServiceProvider.GetRequiredService<ITeamRepository>();
        var players = scope.ServiceProvider.GetRequiredService<IPlayerRepository>();

        var index = PlayerIndex.Build(
            await teams.GetFranchisesAsync(cancellationToken),
            await players.GetAllWithFranchisesAsync(cancellationToken));

        Volatile.Write(ref current, index);
        return index;
    }
}
