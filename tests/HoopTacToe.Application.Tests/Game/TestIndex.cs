using HoopTacToe.Application.Players;
using HoopTacToe.Domain.Entities;

namespace HoopTacToe.Application.Tests.Game;

/// <summary>Builds small player indexes for the game rule tests.</summary>
internal sealed class TestIndex
{
    private readonly List<Team> teams = [];
    private readonly List<Player> players = [];

    public TestIndex WithTeams(int count)
    {
        for (var id = 1; id <= count; id++)
        {
            teams.Add(new Team { Id = id, Code = $"T{id}", Name = $"Team {id}" });
        }

        return this;
    }

    public TestIndex Player(int id, string name, bool wellKnown, bool photo, params int[] teamIds)
    {
        players.Add(new Player
        {
            Id = id,
            BbrefId = $"p{id}",
            FullName = name,
            NormalizedName = NameNormalizer.Normalize(name),
            IsWellKnown = wellKnown,
            PhotoUrl = photo ? $"https://cdn.example.test/{id}.png" : null,
            PhotoAuthor = photo ? $"Author {id}" : null,
            PhotoLicense = photo ? "CC BY 2.0" : null,
            PhotoSourceUrl = photo ? $"https://commons.example.test/File:{name.Replace(' ', '_')}.jpg" : null,
            PlayerTeams = teamIds.Select(t => new PlayerTeam { PlayerId = id, TeamId = t }).ToList(),
        });
        return this;
    }

    /// <summary>
    /// <paramref name="teamCount"/> teams; every pair gets <paramref name="perPair"/> well-known players with a photo,
    /// and every team gets well-known and other one-team players as distractors. Teams 1 and 2 get
    /// <paramref name="firstPairCount"/> shared players instead, if set.
    /// </summary>
    public static TestIndex Full(int teamCount = 8, int perPair = 3, int? firstPairCount = null)
    {
        var index = new TestIndex().WithTeams(teamCount);
        var id = 1;
        for (var a = 1; a <= teamCount; a++)
        {
            for (var b = a + 1; b <= teamCount; b++)
            {
                for (var k = 0; k < (a == 1 && b == 2 ? firstPairCount ?? perPair : perPair); k++)
                {
                    index.Player(id++, $"Pair Player {a} {b} {k}", true, true, a, b);
                }
            }

            for (var k = 0; k < 4; k++)
            {
                index.Player(id++, $"Star Of {a} {k}", true, false, a);
                index.Player(id++, $"Bench Of {a} {k}", false, false, a);
            }
        }

        return index;
    }

    public PlayerIndex Build() => PlayerIndex.Build(teams, players);

    public static IPlayerIndexProvider ProviderFor(PlayerIndex index) => new FixedProvider(index);

    private sealed class FixedProvider(PlayerIndex index) : IPlayerIndexProvider
    {
        public PlayerIndex Current => index;

        public Task<PlayerIndex> ReloadAsync(CancellationToken cancellationToken = default) => Task.FromResult(index);
    }
}
