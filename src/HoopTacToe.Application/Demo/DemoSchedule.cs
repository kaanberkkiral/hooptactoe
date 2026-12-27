using HoopTacToe.Domain.Enums;
using HoopTacToe.Domain.Rules;

namespace HoopTacToe.Application.Demo;

/// <summary>A seeded match between two demo users (indexes into the user list); <paramref name="Winner"/> is null for a draw.</summary>
public sealed record DemoMatch(DifficultyMode Mode, int First, int Second, int? Winner);

/// <summary>Turns the configured win/draw/loss records into matches and boards (pure, so it can be unit-tested).</summary>
public static class DemoSchedule
{
    /// <summary>
    /// Pairs every win with another user's loss and every draw with another user's draw, then shuffles the matches so
    /// each history mixes modes and results. Throws if the records cannot be paired (e.g. a user would have to play against themselves).
    /// </summary>
    public static IReadOnlyList<DemoMatch> Plan(IReadOnlyList<DemoUser> users, Random random)
    {
        ArgumentNullException.ThrowIfNull(users);
        ArgumentNullException.ThrowIfNull(random);

        var matches = new List<DemoMatch>();
        foreach (var mode in Enum.GetValues<DifficultyMode>())
        {
            var wins = users.Select(u => u.RecordFor(mode).Wins).ToArray();
            var draws = users.Select(u => u.RecordFor(mode).Draws).ToArray();
            var losses = users.Select(u => u.RecordFor(mode).Losses).ToArray();

            // The user with the most open wins and losses goes first, so no one is left over with results only they could take.
            var open = wins.Zip(losses, (w, l) => w + l).ToArray();
            while (Busiest(open, except: -1) is { } user)
            {
                var (winner, loser) = wins[user] > 0 && Busiest(losses, except: user) is { } other
                    ? (user, other)
                    : (Busiest(wins, except: user) ?? throw Unpairable(mode), user);
                if (losses[loser] == 0)
                {
                    throw Unpairable(mode);
                }

                (wins[winner], losses[loser]) = (wins[winner] - 1, losses[loser] - 1);
                (open[winner], open[loser]) = (open[winner] - 1, open[loser] - 1);
                matches.Add(new DemoMatch(mode, winner, loser, winner));
            }

            while (Busiest(draws, except: -1) is { } first)
            {
                draws[first]--;
                var second = Busiest(draws, except: first) ?? throw Unpairable(mode);
                draws[second]--;
                matches.Add(new DemoMatch(mode, first, second, null));
            }
        }

        return matches.OrderBy(_ => random.Next()).ToList();
    }

    /// <summary>
    /// Final cells, row by row: a won match ends with the winner's line and two cells of the loser; a draw ends with a
    /// full board and no line.
    /// </summary>
    public static IReadOnlyList<Mark?> Board(Mark? winner, Random random)
    {
        ArgumentNullException.ThrowIfNull(random);

        if (winner is not { } mark)
        {
            return [Mark.X, Mark.X, Mark.O, Mark.O, Mark.O, Mark.X, Mark.X, Mark.O, Mark.X];
        }

        var line = BoardLines.All[random.Next(BoardLines.All.Count)];
        var loser = mark == Mark.X ? Mark.O : Mark.X;
        var others = Enumerable.Range(0, BoardLines.CellCount).Except(line).OrderBy(_ => random.Next()).Take(2).ToHashSet();
        return Enumerable.Range(0, BoardLines.CellCount)
            .Select(i => line.Contains(i) ? mark : others.Contains(i) ? loser : (Mark?)null)
            .ToList();
    }

    private static int? Busiest(int[] counts, int except)
    {
        int? best = null;
        for (var i = 0; i < counts.Length; i++)
        {
            if (i != except && counts[i] > 0 && (best is null || counts[i] > counts[best.Value]))
            {
                best = i;
            }
        }

        return best;
    }

    private static InvalidOperationException Unpairable(DifficultyMode mode) =>
        new($"DemoSeed: the {mode} results cannot be paired between different users.");
}
