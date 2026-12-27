using HoopTacToe.Application.Abstractions;
using HoopTacToe.Application.Accounts;
using Microsoft.Extensions.Options;

namespace HoopTacToe.Application.Players;

/// <summary>A name suggestion; career years tell namesakes apart. Says nothing about the current cell.</summary>
public sealed record PlayerSuggestionDto(int Id, string FullName, int FromYear, int ToYear);

public interface IPlayerSearchService
{
    /// <summary>UC-09 Hard mode: suggestions while typing; empty for text shorter than the configured minimum.</summary>
    IReadOnlyList<PlayerSuggestionDto> Suggest(string? text);
}

/// <summary>
/// Every typed word must start a word of the name ("leb jam" → LeBron James), so suggestions follow the typing;
/// if that finds too few, close fuzzy matches (typos) fill up. Well-known players and longer careers come first
/// within the same match quality, which is independent of the cell being answered.
/// </summary>
internal sealed class PlayerSearchService(IPlayerIndexProvider indexProvider, INameMatcher nameMatcher, IOptions<AccountOptions> options)
    : IPlayerSearchService
{
    public IReadOnlyList<PlayerSuggestionDto> Suggest(string? text)
    {
        var settings = options.Value;
        var query = NameNormalizer.Normalize(text ?? string.Empty);
        if (query.Length < settings.PlayerSearchMinLength)
        {
            return [];
        }

        var index = indexProvider.Current;
        var words = query.Split(' ');
        var byPrefix = index.Players
            .Where(p => words.All(w => p.NormalizedName.Split(' ').Any(n => n.StartsWith(w, StringComparison.Ordinal))))
            .OrderByDescending(p => p.NormalizedName == query)
            .ThenByDescending(p => p.IsWellKnown)
            .ThenByDescending(p => p.ToYear - p.FromYear)
            .ThenBy(p => p.FullName, StringComparer.Ordinal)
            .Take(settings.PlayerSearchMaxResults)
            .ToList();

        if (byPrefix.Count < settings.PlayerSearchMaxResults)
        {
            var taken = byPrefix.Select(p => p.Id).ToHashSet();
            byPrefix.AddRange(index.Players
                .Where(p => !taken.Contains(p.Id))
                .Select(p => (Player: p, Score: nameMatcher.ScoreAtLeast(query, p.NormalizedName, settings.PlayerSearchFuzzyMinScore)))
                .Where(s => s.Score >= settings.PlayerSearchFuzzyMinScore)
                .OrderByDescending(s => s.Score)
                .ThenByDescending(s => s.Player.IsWellKnown)
                .Take(settings.PlayerSearchMaxResults - byPrefix.Count)
                .Select(s => s.Player));
        }

        return byPrefix.Select(p => new PlayerSuggestionDto(p.Id, p.FullName, p.FromYear, p.ToYear)).ToList();
    }
}
