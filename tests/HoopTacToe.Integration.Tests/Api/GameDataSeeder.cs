using HoopTacToe.Application.Players;
using HoopTacToe.Domain.Entities;
using HoopTacToe.Integration.Tests.Persistence;
using HoopTacToe.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace HoopTacToe.Integration.Tests.Api;

/// <summary>A small playable dataset: 8 franchises, 3 well-known players with a photo per pair, distractors per team.</summary>
internal static class GameDataSeeder
{
    public static async Task SeedAsync(IServiceProvider services)
    {
        await using (var scope = services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<HoopTacToeDbContext>();
            var teams = Enumerable.Range(1, 8).Select(i => DbContextTests.NewTeam($"T{i}")).ToList();
            db.Teams.AddRange(teams);

            var stints = new List<(Player Player, Team[] Teams)>();
            for (var a = 0; a < teams.Count; a++)
            {
                for (var b = a + 1; b < teams.Count; b++)
                {
                    for (var k = 0; k < 3; k++)
                    {
                        stints.Add((NbaDataRepositoryTests.NewPlayer($"p{a}{b}{k}", $"Pair Player {a} {b} {k}"), [teams[a], teams[b]]));
                    }
                }

                for (var k = 0; k < 4; k++)
                {
                    stints.Add((NbaDataRepositoryTests.NewPlayer($"s{a}{k}", $"Star Of {a} {k}", photo: false), [teams[a]]));
                }
            }

            db.Players.AddRange(stints.Select(s => s.Player));
            await db.SaveChangesAsync();

            db.PlayerTeams.AddRange(stints.SelectMany(s => s.Teams.Select(t => new PlayerTeam
            {
                PlayerId = s.Player.Id,
                TeamId = t.Id,
                FromSeason = 2000,
                ToSeason = 2005,
            })));
            await db.SaveChangesAsync();
        }

        var index = await services.GetRequiredService<IPlayerIndexProvider>().ReloadAsync();
        Assert.Equal(28, index.Pairs.Count);
    }

    public static async Task<int> UserIdAsync(IServiceProvider services, string userName)
    {
        await using var scope = services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<HoopTacToeDbContext>().Users
            .Where(u => u.UserName == userName).Select(u => u.Id).SingleAsync();
    }
}
