using HoopTacToe.Infrastructure.Import;

namespace HoopTacToe.Integration.Tests.Import;

/// <summary>Sanity checks of PROJECT.md §5 on the real dataset (skipped when data/raw is missing).</summary>
public class RealDatasetTests
{
    private static readonly Lazy<ImportedDataset> Dataset = new(() => DatasetReader.Read(TestPaths.RawDataset, RealOptions()));

    [RequiresDatasetFact]
    public void SanityStints_MatchTheSpec()
    {
        Assert.Equal(["CLE", "LAL", "MIA"], Franchises("jamesle01"));
        Assert.Equal(["BOS", "LAL", "MIA", "MIL", "OKC"], Franchises("paytoga01")); // OKC as SEA
        Assert.Equal(["BKN", "BOS", "MIN"], Franchises("garneke01")); // BKN as BRK
    }

    [RequiresDatasetFact]
    public void Dataset_HasThirtyFranchisesAndAboutAThousandTwoHundredFortyOneWellKnownPlayers()
    {
        Assert.Equal(30, Dataset.Value.Teams.Count);
        Assert.Equal(1241, Dataset.Value.Players.Count(p => p.IsWellKnown));
    }

    [RequiresDatasetFact]
    public void EveryFranchisePair_HasAtLeastThreeWellKnownCandidates() =>
        AssertEveryPairHasThreeCandidates(p => p.IsWellKnown);

    [RequiresDatasetFact]
    public void EveryFranchisePair_HasAtLeastThreeEasyCandidates_WithCommonsPortraits()
    {
        Assert.Equal(760, Dataset.Value.Players.Count(p => p.IsWellKnown && p.PhotoUrl is not null));
        AssertEveryPairHasThreeCandidates(p => p.IsWellKnown && p.PhotoUrl is not null);
    }

    internal static DatasetOptions RealOptions() => new()
    {
        FranchiseMappingPath = TestPaths.FranchiseMapping,
        PersonMapPath = TestPaths.PersonMap,
        CommonsPhotosPath = TestPaths.CommonsPhotos,
    };

    private static void AssertEveryPairHasThreeCandidates(Func<Domain.Entities.Player, bool> candidate)
    {
        var candidates = Dataset.Value.Players.Where(candidate).Select(p => p.BbrefId).ToHashSet();
        var franchisesByPlayer = Dataset.Value.Stints
            .Where(s => candidates.Contains(s.BbrefId))
            .GroupBy(s => s.BbrefId)
            .Select(g => g.Select(s => s.TeamCode).ToHashSet())
            .ToList();
        var codes = Dataset.Value.Teams.Select(t => t.Code).ToArray();

        var pairs = (from a in codes
                     from b in codes
                     where string.CompareOrdinal(a, b) < 0
                     select (a, b, count: franchisesByPlayer.Count(f => f.Contains(a) && f.Contains(b)))).ToList();

        Assert.Equal(435, pairs.Count);
        Assert.All(pairs, p => Assert.True(p.count >= 3, $"{p.a}-{p.b} has {p.count} candidates"));
    }

    private static string[] Franchises(string bbrefId) =>
        Dataset.Value.Stints.Where(s => s.BbrefId == bbrefId).Select(s => s.TeamCode).Order(StringComparer.Ordinal).ToArray();
}
