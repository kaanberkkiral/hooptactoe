using System.Globalization;
using HoopTacToe.Application.Game;
using HoopTacToe.Application.Players;
using HoopTacToe.Domain.Enums;
using Microsoft.Extensions.Options;
using Xunit.Abstractions;

namespace HoopTacToe.Integration.Tests.Game;

/// <summary>SC-4: at least 90 % of misspelled names reach the intended player, none silently reaches another one.</summary>
public class TypoRecognitionTests(ITestOutputHelper output)
{
    private static readonly AnswerValidator Validator = new(Options.Create(new GameOptions()));

    private enum Verdict { Resolved, Asked, NotRecognized, OtherPlayer }

    /// <summary>160 misspellings written by hand (100 before the first measurement, 60 as a second, harder set) (TestData/misspellings.csv).</summary>
    [RequiresDatasetFact]
    public void HandWrittenMisspellings_MeetSc4()
    {
        var index = RealGameDataTests.RealIndex;
        var path = Path.Combine(TestPaths.RepositoryRoot, "tests", "HoopTacToe.Integration.Tests", "TestData", "misspellings.csv");
        var results = File.ReadLines(path).Skip(1).Select(l => l.Split(',')).Select(c => (Typed: c[0], Intended: c[1], Result: Check(index, c[0], c[1]))).ToList();

        Write("typo_results.csv", results);
        AssertSc4(results);
    }

    /// <summary>Every well-known player with one random slip of each kind (fixed seed).</summary>
    [RequiresDatasetFact]
    public void OneLetterSlips_OfEveryWellKnownPlayer_MeetSc4()
    {
        var index = RealGameDataTests.RealIndex;
        var random = new Random(4);
        var names = index.Names.Where(n => index.GetPlayersByName(n).Any(p => p.IsWellKnown)).Order(StringComparer.Ordinal).ToList();
        var results = new List<(string Typed, string Intended, (Verdict, string) Result)>();
        foreach (var name in names)
        {
            foreach (var typed in Slips(name, random).Where(t => index.GetPlayersByName(t).Count == 0))
            {
                results.Add((typed, name, Check(index, typed, name)));
            }
        }

        Write("slip_results.csv", results);
        AssertSc4(results);
    }

    private static IEnumerable<string> Slips(string name, Random random)
    {
        int Letter(int max) { int i; do { i = random.Next(max); } while (name[i] == ' '); return i; }
        var missing = Letter(name.Length);
        yield return name.Remove(missing, 1);
        var doubled = Letter(name.Length);
        yield return name.Insert(doubled, name[doubled].ToString());
        var wrong = Letter(name.Length);
        yield return name.Remove(wrong, 1).Insert(wrong, ((char)('a' + random.Next(26))).ToString());
        int swap;
        do { swap = Letter(name.Length - 1); } while (name[swap + 1] == ' ');
        yield return name[..swap] + name[swap + 1] + name[swap] + name[(swap + 2)..];
    }

    private static (Verdict, string) Check(PlayerIndex index, string typed, string intended)
    {
        var goal = NameNormalizer.Normalize(intended);
        Assert.NotEmpty(index.GetPlayersByName(goal));
        var cell = new GridCell(0, 0, index.Teams[0].Id, index.Teams[1].Id, null, []);
        var check = Validator.ValidateText(index, cell, typed);
        if (check.PlayerId is not { } id)
        {
            return (check.Outcome == AttemptOutcome.Ambiguous ? Verdict.Asked : Verdict.NotRecognized, "");
        }

        var found = index.GetPlayer(id)!.FullName;
        return (NameNormalizer.Normalize(found) == goal ? Verdict.Resolved : Verdict.OtherPlayer, found);
    }

    private void Write(string file, List<(string Typed, string Intended, (Verdict V, string Found) Result)> results)
    {
        File.WriteAllLines(Path.Combine(Path.GetTempPath(), file), results.Select(r => $"{r.Typed},{r.Intended},{r.Result.V},{r.Result.Found}").Prepend("typed,intended,verdict,recognized"));
        foreach (var g in results.GroupBy(r => r.Result.V))
        {
            output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{g.Key}: {g.Count()} of {results.Count} ({100.0 * g.Count() / results.Count:0.0} %)"));
        }
    }

    private static void AssertSc4(List<(string Typed, string Intended, (Verdict V, string Found) Result)> results)
    {
        Assert.DoesNotContain(results, r => r.Result.V == Verdict.OtherPlayer);
        Assert.True(results.Count(r => r.Result.V == Verdict.Resolved) >= 0.9 * results.Count);
    }
}
