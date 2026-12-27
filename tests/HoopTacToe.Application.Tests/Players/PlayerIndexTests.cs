using HoopTacToe.Application.Players;
using HoopTacToe.Domain.Entities;

namespace HoopTacToe.Application.Tests.Players;

public class PlayerIndexTests
{
    private const int Cle = 1, Mia = 2, Lal = 3, Bos = 4;

    private static readonly Team[] Teams =
    [
        new() { Id = Cle, Code = "CLE" },
        new() { Id = Mia, Code = "MIA" },
        new() { Id = Lal, Code = "LAL" },
        new() { Id = Bos, Code = "BOS" },
    ];

    private static readonly Player[] Players =
    [
        NewPlayer(10, "LeBron James", wellKnown: true, photo: true, Cle, Mia, Lal),
        NewPlayer(11, "Ray Allen", wellKnown: true, photo: false, Bos, Mia),
        NewPlayer(12, "Bench Player", wellKnown: false, photo: true, Cle, Mia),
    ];

    [Fact]
    public void Build_CreatesOnePairPerFranchiseCombinationWithCounts()
    {
        var index = PlayerIndex.Build(Teams, Players);

        var cleMia = index.GetPair(Mia, Cle)!; // order does not matter
        Assert.Equal([10, 12], cleMia.PlayerIds);
        Assert.Equal(1, cleMia.WellKnownCount);
        Assert.Equal(1, cleMia.WellKnownWithPhotoCount);

        var bosMia = index.GetPair(Bos, Mia)!;
        Assert.Equal((1, 0), (bosMia.WellKnownCount, bosMia.WellKnownWithPhotoCount));

        Assert.Null(index.GetPair(Bos, Lal));
        Assert.Equal(4, index.Pairs.Count); // CLE-MIA, CLE-LAL, MIA-LAL, BOS-MIA
        Assert.True(index.IsLoaded);
    }

    [Fact]
    public void PlayedForBoth_IsTheCellAnswerRule()
    {
        var index = PlayerIndex.Build(Teams, Players);

        Assert.True(index.PlayedForBoth(10, Lal, Cle));
        Assert.False(index.PlayedForBoth(11, Cle, Mia));
        Assert.False(index.PlayedForBoth(999, Cle, Mia));
    }

    [Fact]
    public void Empty_IsNotLoaded()
    {
        Assert.False(PlayerIndex.Empty.IsLoaded);
        Assert.Empty(PlayerIndex.Empty.Pairs);
    }

    private static Player NewPlayer(int id, string name, bool wellKnown, bool photo, params int[] teamIds) => new()
    {
        Id = id,
        FullName = name,
        NormalizedName = NameNormalizer.Normalize(name),
        IsWellKnown = wellKnown,
        PhotoUrl = photo ? $"https://cdn.example.test/{id}.png" : null,
        PlayerTeams = teamIds.Select(t => new PlayerTeam { PlayerId = id, TeamId = t }).ToList(),
    };
}
