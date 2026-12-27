using HoopTacToe.Application.Abstractions.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace HoopTacToe.Infrastructure.NbaData;

/// <summary>Server commands run from the command line (see Program.cs).</summary>
public static class NbaDataCommands
{
    /// <summary>Players whose current team is easy to verify by hand (traded in the last seasons).</summary>
    private static readonly string[] KeyCheckNames = ["LeBron James", "Kevin Durant", "Luka Doncic", "Jimmy Butler", "De'Aaron Fox"];

    /// <summary>
    /// "Key check on day one" (ROADMAP M7): shows what BALLDONTLIE reports as the current team of a few players, so a
    /// person can judge whether the free tier's team data is up to date.
    /// </summary>
    public static async Task CheckBallDontLieAsync(IServiceProvider services, TextWriter output)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(output);

        var client = services.GetRequiredService<BallDontLieClient>();
        foreach (var name in KeyCheckNames)
        {
            var found = await client.SearchAsync(name.Split(' ')[^1]);
            var match = found.FirstOrDefault(p => string.Equals($"{p.FirstName} {p.LastName}", name, StringComparison.OrdinalIgnoreCase)
                || Application.Players.NameNormalizer.Normalize($"{p.FirstName} {p.LastName}") == Application.Players.NameNormalizer.Normalize(name));
            await output.WriteLineAsync(match is null
                ? $"{name,-16} not found"
                : $"{name,-16} team {match.Team?.Abbreviation ?? "-",-4} (BALLDONTLIE id {match.Id}, draft {match.DraftYear?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "-"})");
        }
    }

    /// <summary>Gives a registered user the Admin role.</summary>
    public static async Task<bool> MakeAdminAsync(IServiceProvider services, string userName)
    {
        await using var scope = services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IUserAccountStore>().MakeAdminAsync(userName);
    }
}
