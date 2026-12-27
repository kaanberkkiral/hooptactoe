using HoopTacToe.Application.Players;
using HoopTacToe.Domain.Enums;

namespace HoopTacToe.Application.Game;

public interface IOptionBuilder
{
    /// <summary>The target plus <paramref name="count"/> − 1 distractors, shuffled and keyed 'A', 'B', ….</summary>
    IReadOnlyList<GridOption> Build(PlayerIndex index, DifficultyMode mode, int rowTeamId, int columnTeamId, int targetPlayerId, int count);
}

/// <summary>
/// Distractors are never valid for the cell (PROJECT.md §2) and never share a name with a valid player, so a
/// namesake cannot look like a second correct option. Players who played for exactly one of the two franchises are
/// preferred because they are plausible; others fill up if there are too few. Easy: distractors are well known too.
/// All options have distinct names.
/// </summary>
internal sealed class OptionBuilder(Random? random = null) : IOptionBuilder
{
    private readonly Random random = random ?? Random.Shared;

    public IReadOnlyList<GridOption> Build(PlayerIndex index, DifficultyMode mode, int rowTeamId, int columnTeamId, int targetPlayerId, int count)
    {
        ArgumentNullException.ThrowIfNull(index);
        ArgumentOutOfRangeException.ThrowIfLessThan(count, 2);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(count, 5);

        if (!index.PlayedForBoth(targetPlayerId, rowTeamId, columnTeamId))
        {
            throw new ArgumentException("The target did not play for both franchises.", nameof(targetPlayerId));
        }

        var validNames = (index.GetPair(rowTeamId, columnTeamId)?.PlayerIds ?? [])
            .Select(id => index.GetPlayer(id)!.NormalizedName)
            .ToHashSet(StringComparer.Ordinal);

        var eligible = index.Players
            .Where(p => !validNames.Contains(p.NormalizedName) && (mode != DifficultyMode.Easy || p.IsWellKnown))
            .ToArray();
        random.Shuffle(eligible);

        var names = new HashSet<string>(StringComparer.Ordinal);
        var distractors = eligible
            .OrderByDescending(p => p.TeamIds.Contains(rowTeamId) || p.TeamIds.Contains(columnTeamId)) // stable: keeps the shuffle
            .Where(p => names.Add(p.NormalizedName))
            .Take(count - 1)
            .Select(p => p.Id)
            .ToList();

        if (distractors.Count < count - 1)
        {
            throw new InvalidOperationException($"Only {distractors.Count} distractors available for {mode}, {count - 1} needed.");
        }

        var playerIds = distractors.Append(targetPlayerId).ToArray();
        random.Shuffle(playerIds);
        return playerIds
            .Select((id, i) => new GridOption((char)('A' + i), id, id == targetPlayerId))
            .ToArray();
    }
}
