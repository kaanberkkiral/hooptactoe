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
/// <item>Ambiguous (no penalty): the text is empty or only words of a longer name (e.g. a surname alone).</item>
/// <item>Otherwise the name with the fewest typing mistakes is taken, up to <see cref="GameOptions.NameMaxTypos"/>
/// (<see cref="TypoFinder"/>); two equally close names are ambiguous, so the game never guesses between them.</item>
/// <item>Anything else is wrong.</item>
/// </list>
/// </summary>
internal sealed class AnswerValidator(IOptions<GameOptions> options) : IAnswerValidator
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

        var name = query;
        if (index.GetPlayersByName(query).Count == 0)
        {
            if (IsPartOfAName(index, query))
            {
                return new AnswerCheck(AttemptOutcome.Ambiguous);
            }

            var closest = TypoFinder.Closest(index.Names, query, options.Value.NameMaxTypos, out var ambiguous);
            if (closest is null)
            {
                return new AnswerCheck(ambiguous ? AttemptOutcome.Ambiguous : AttemptOutcome.Wrong);
            }

            name = closest;
        }

        var namesakes = index.GetPlayersByName(name);
        var valid = namesakes.FirstOrDefault(p => index.PlayedForBoth(p.Id, cell.RowTeamId, cell.ColumnTeamId));
        return valid is not null
            ? new AnswerCheck(AttemptOutcome.Correct, valid.Id)
            : new AnswerCheck(AttemptOutcome.Wrong, namesakes[0].Id);
    }

    /// <summary>Every typed word is a word of some longer name ("johnson", "magic").</summary>
    private static bool IsPartOfAName(PlayerIndex index, string query)
    {
        var words = query.Split(' ');
        return index.Names.Any(n =>
        {
            var nameWords = n.Split(' ');
            return nameWords.Length > words.Length && words.All(nameWords.Contains);
        });
    }
}
