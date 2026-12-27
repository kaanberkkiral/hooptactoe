using HoopTacToe.Application.Abstractions;
using HoopTacToe.Application.Players;
using HoopTacToe.Domain.Enums;
using Microsoft.Extensions.Options;

namespace HoopTacToe.Application.Game;

/// <summary>Verdict for one answer; <paramref name="PlayerId"/> is the chosen or recognized player, if any.</summary>
public sealed record AnswerCheck(AttemptOutcome Outcome, int? PlayerId = null);

public interface IAnswerValidator
{
    /// <summary>Easy/Medium: the option with <paramref name="optionKey"/> is correct; an unknown key is wrong.</summary>
    AnswerCheck ValidateOption(GridCell cell, char optionKey);

    /// <summary>Hard: recognizes the typed name and checks that the player played for both franchises of the cell.</summary>
    AnswerCheck ValidateText(PlayerIndex index, GridCell cell, string text);
}

/// <summary>
/// Hard mode name rules (PROJECT.md §2):
/// <list type="number">
/// <item>An exact normalized name wins; namesakes count as one name, correct if any of them played for both teams.</item>
/// <item>Otherwise the whole typed name is scored against every name; the best one at or above
/// <see cref="GameOptions.NameMatchMinScore"/> is taken, so small typos are accepted.</item>
/// <item>Ambiguous (no penalty): another name scores within <see cref="GameOptions.NameMatchAmbiguityMargin"/> of the best,
/// or nothing matches but the text is part of a name (e.g. a surname alone), or the text is empty.</item>
/// <item>Anything else is wrong.</item>
/// </list>
/// </summary>
internal sealed class AnswerValidator(INameMatcher nameMatcher, IOptions<GameOptions> options) : IAnswerValidator
{
    public AnswerCheck ValidateOption(GridCell cell, char optionKey)
    {
        ArgumentNullException.ThrowIfNull(cell);

        var option = cell.Options.FirstOrDefault(o => o.Key == char.ToUpperInvariant(optionKey));
        return option is null
            ? new AnswerCheck(AttemptOutcome.Wrong)
            : new AnswerCheck(option.IsCorrect ? AttemptOutcome.Correct : AttemptOutcome.Wrong, option.PlayerId);
    }

    public AnswerCheck ValidateText(PlayerIndex index, GridCell cell, string text)
    {
        ArgumentNullException.ThrowIfNull(index);
        ArgumentNullException.ThrowIfNull(cell);

        var query = NameNormalizer.Normalize(text ?? string.Empty);
        if (query.Length == 0)
        {
            return new AnswerCheck(AttemptOutcome.Ambiguous);
        }

        var ambiguous = false;
        var name = index.GetPlayersByName(query).Count > 0 ? query : BestFuzzyName(index, query, out ambiguous);
        if (name is null)
        {
            return new AnswerCheck(ambiguous || IsPartOfAName(index, query) ? AttemptOutcome.Ambiguous : AttemptOutcome.Wrong);
        }

        var namesakes = index.GetPlayersByName(name);
        var valid = namesakes.FirstOrDefault(p => index.PlayedForBoth(p.Id, cell.RowTeamId, cell.ColumnTeamId));
        return valid is not null
            ? new AnswerCheck(AttemptOutcome.Correct, valid.Id)
            : new AnswerCheck(AttemptOutcome.Wrong, namesakes[0].Id);
    }

    /// <summary>The single best name above the threshold; null with <paramref name="ambiguous"/> when two names are too close.</summary>
    private string? BestFuzzyName(PlayerIndex index, string query, out bool ambiguous)
    {
        var settings = options.Value;
        var scored = index.Names
            .Select(n => (Name: n, Score: nameMatcher.ScoreAtLeast(query, n, settings.NameMatchMinScore)))
            .Where(s => s.Score >= settings.NameMatchMinScore)
            .OrderByDescending(s => s.Score)
            .Take(2)
            .ToArray();

        ambiguous = scored.Length == 2 && scored[0].Score - scored[1].Score <= settings.NameMatchAmbiguityMargin;
        return scored.Length == 0 || ambiguous ? null : scored[0].Name;
    }

    /// <summary>Every typed word is a word of some player's name ("johnson", "magic").</summary>
    private static bool IsPartOfAName(PlayerIndex index, string query)
    {
        var words = query.Split(' ');
        return index.Names.Any(n =>
        {
            var nameWords = n.Split(' ');
            return words.All(nameWords.Contains);
        });
    }
}
