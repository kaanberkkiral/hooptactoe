using HoopTacToe.Domain.Enums;

namespace HoopTacToe.Application.Demo;

/// <summary>
/// Demo data for the supervisor demo and the screenshots (section <c>DemoSeed</c> in appsettings.json, ROADMAP M9).
/// The password is not in appsettings: set <c>DemoSeed:Password</c> with user-secrets or an environment variable.
/// </summary>
public sealed class DemoSeedOptions
{
    public const string SectionName = "DemoSeed";

    /// <summary>Password of every demo user; required by the seed command.</summary>
    public string? Password { get; set; }

    /// <summary>Demo users get <c>{userName}@{EmailDomain}</c>.</summary>
    public string EmailDomain { get; set; } = "demo.hooptactoe.test";

    /// <summary>Time between two seeded matches; the newest one ends about now.</summary>
    public int MatchSpacingMinutes { get; set; } = 90;

    public int MatchMinutes { get; set; } = 4;

    public List<DemoUser> Users { get; set; } = [];

    internal IEnumerable<string> Validate()
    {
        if (MatchSpacingMinutes < 1 || MatchMinutes < 1 || MatchMinutes > MatchSpacingMinutes)
        {
            yield return "DemoSeed:MatchMinutes must be 1 to MatchSpacingMinutes.";
        }

        if (Users.Select(u => u.UserName.ToUpperInvariant()).Distinct().Count() != Users.Count)
        {
            yield return "DemoSeed:Users must have distinct names.";
        }

        foreach (var mode in Enum.GetValues<DifficultyMode>())
        {
            var records = Users.Select(u => u.RecordFor(mode)).ToList();
            if (records.Any(r => r.Wins < 0 || r.Draws < 0 || r.Losses < 0))
            {
                yield return $"DemoSeed: {mode} results must not be negative.";
            }

            // Every win is someone else's loss and every draw has two sides.
            if (records.Sum(r => r.Wins) != records.Sum(r => r.Losses) || records.Sum(r => r.Draws) % 2 != 0)
            {
                yield return $"DemoSeed: {mode} wins must equal losses and draws must be even.";
            }
        }
    }
}

public sealed class DemoUser
{
    public string UserName { get; set; } = string.Empty;

    public bool IsAdmin { get; set; }

    public DemoRecord Easy { get; set; } = new();

    public DemoRecord Medium { get; set; } = new();

    public DemoRecord Hard { get; set; } = new();

    public DemoRecord RecordFor(DifficultyMode mode) => mode switch
    {
        DifficultyMode.Easy => Easy,
        DifficultyMode.Medium => Medium,
        DifficultyMode.Hard => Hard,
        _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, null),
    };
}

/// <summary>Finished matches a demo user has in one mode.</summary>
public sealed class DemoRecord
{
    public int Wins { get; set; }

    public int Draws { get; set; }

    public int Losses { get; set; }
}
