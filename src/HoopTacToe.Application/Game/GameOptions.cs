using HoopTacToe.Domain.Enums;

namespace HoopTacToe.Application.Game;

/// <summary>Per-mode question settings.</summary>
public sealed class ModeOptions
{
    /// <summary>Multiple-choice options per question; 0 means free text (Hard).</summary>
    public int OptionCount { get; set; }

    public int AnswerSeconds { get; set; }
}

/// <summary>Game rules that are configuration (section <c>Game</c> in appsettings.json, PROJECT.md §2–3).</summary>
public sealed class GameOptions
{
    public const string SectionName = "Game";

    public ModeOptions Easy { get; set; } = new() { OptionCount = 4, AnswerSeconds = 10 };

    public ModeOptions Medium { get; set; } = new() { OptionCount = 5, AnswerSeconds = 10 };

    public ModeOptions Hard { get; set; } = new() { OptionCount = 0, AnswerSeconds = 20 };

    public int CountdownSeconds { get; set; } = 5;

    /// <summary>Time for the coin flip animation between the CoinFlip message and the first pick request.</summary>
    public int CoinFlipSeconds { get; set; } = 3;

    public int PickSeconds { get; set; } = 5;

    public int ReconnectGraceSeconds { get; set; } = 30;

    /// <summary>Hard mode: after a wrong answer the player cannot submit for this long.</summary>
    public int HardPenaltySeconds { get; set; } = 2;

    /// <summary>
    /// Minimum valid answers per cell for a grid; in Easy mode these must be well-known players with a photo.
    /// </summary>
    public int MinCandidatesPerCell { get; set; } = 3;

    /// <summary>Hard mode: most typing mistakes in a name that still counts as that player (names under ten letters: one).</summary>
    public int NameMaxTypos { get; set; } = 2;

    public ModeOptions For(DifficultyMode mode) => mode switch
    {
        DifficultyMode.Easy => Easy,
        DifficultyMode.Medium => Medium,
        DifficultyMode.Hard => Hard,
        _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, null),
    };

    internal IEnumerable<string> Validate()
    {
        foreach (var (name, mode, minOptions) in new[] { ("Easy", Easy, 2), ("Medium", Medium, 2), ("Hard", Hard, 0) })
        {
            if (mode.OptionCount < minOptions || mode.OptionCount > 5)
            {
                yield return $"{name}.OptionCount must be between {minOptions} and 5 (option keys A–E).";
            }

            if (mode.AnswerSeconds <= 0)
            {
                yield return $"{name}.AnswerSeconds must be positive.";
            }
        }

        if (Hard.OptionCount != 0)
        {
            yield return "Hard.OptionCount must be 0 (free text).";
        }

        if (CountdownSeconds < 0 || CoinFlipSeconds < 0 || PickSeconds <= 0 || ReconnectGraceSeconds < 0 || HardPenaltySeconds < 0)
        {
            yield return "Timer values must not be negative (PickSeconds must be positive).";
        }

        if (MinCandidatesPerCell < 1)
        {
            yield return "MinCandidatesPerCell must be at least 1.";
        }

        if (NameMaxTypos is < 1 or > 3)
        {
            yield return "NameMaxTypos must be 1–3.";
        }
    }
}
