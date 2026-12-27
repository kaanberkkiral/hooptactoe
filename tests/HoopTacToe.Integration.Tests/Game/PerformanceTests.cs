using System.Diagnostics;
using HoopTacToe.Application.Game;
using HoopTacToe.Application.Matches;
using HoopTacToe.Application.Players;
using HoopTacToe.Application.Accounts;
using HoopTacToe.Domain.Enums;
using HoopTacToe.Infrastructure.Matching;
using Microsoft.Extensions.Options;
using Xunit.Abstractions;

namespace HoopTacToe.Integration.Tests.Game;

/// <summary>
/// RAD performance requirements measured on the real dataset (4,906 players). The numbers go to the test output
/// for the thesis test report; each test fails if its requirement is missed.
/// </summary>
public class PerformanceTests(ITestOutputHelper output)
{
    private const int Runs = 200;

    [RequiresDatasetFact]
    [Trait("Category", "NFR-P2")]
    public void BoardGeneration_TakesLessThanOneSecond() // NFR-P2
    {
        var index = RealGameDataTests.RealIndex;
        foreach (var mode in Enum.GetValues<DifficultyMode>())
        {
            var generator = new GridGenerator(new FixedProvider(index), new OptionBuilder(new Random(1)), Options.Create(new GameOptions()), new Random(1));
            var times = Measure(() => generator.Generate(mode));
            Report($"Board generation {mode}", times);
            Assert.True(Percentile(times, 99) < 1000);
        }
    }

    [RequiresDatasetFact]
    [Trait("Category", "NFR-P3")]
    public void NameResolution_TakesLessThan100Milliseconds() // NFR-P3
    {
        var index = RealGameDataTests.RealIndex;
        var validator = new AnswerValidator(new FuzzyNameMatcher(), Options.Create(new GameOptions()));
        var search = new PlayerSearchService(new FixedProvider(index), new FuzzyNameMatcher(), Options.Create(new AccountOptions()));
        var lal = index.Teams.Single(t => t.Code == "LAL").Id;
        var mia = index.Teams.Single(t => t.Code == "MIA").Id;
        var cell = new GridCell(0, 0, lal, mia, null, []);

        // A typo forces the full fuzzy scan over every name: the slowest case.
        var typo = Measure(() => validator.ValidateText(index, cell, "Shaquile O'Neil"));
        var exact = Measure(() => validator.ValidateText(index, cell, "LeBron James"));
        var suggest = Measure(() => search.Suggest("lebrn"));
        Report("Hard answer, typo (full fuzzy scan)", typo);
        Report("Hard answer, exact name", exact);
        Report("Name suggestions while typing", suggest);

        Assert.True(Percentile(typo, 95) < 100);
        Assert.True(Percentile(suggest, 95) < 100);
    }

    [RequiresDatasetFact]
    [Trait("Category", "NFR-P1")]
    public void ServerSideAnswerProcessing_TakesLessThan50Milliseconds() // NFR-P1 (server part)
    {
        var index = RealGameDataTests.RealIndex;
        var options = new GameOptions();
        var validator = new AnswerValidator(new FuzzyNameMatcher(), Options.Create(options));
        var grid = new GridGenerator(new FixedProvider(index), new OptionBuilder(new Random(2)), Options.Create(options), new Random(2))
            .Generate(DifficultyMode.Hard);
        var setup = new MatchSetup(1, DifficultyMode.Hard,
            new MatchPlayer(1, "x", Mark.X, 11, 800), new MatchPlayer(2, "o", Mark.O, 12, 800),
            grid, Enumerable.Range(100, 9).ToList(), index);

        var times = new List<double>();
        for (var run = 0; run < Runs; run++)
        {
            var engine = new MatchEngine(setup, options, validator, new Random(run));
            var now = DateTimeOffset.UnixEpoch;
            engine.Start(now);
            engine.Handle(new TimerInput(TimerKind.Countdown, 0), now);
            engine.Handle(new TimerInput(TimerKind.CoinFlip, 0), now);
            engine.Handle(new TimerInput(TimerKind.PickDeadline, 1), now); // opens question 1

            // A wrong typed answer: validation with a full fuzzy scan plus the engine's bookkeeping.
            var watch = Stopwatch.StartNew();
            engine.Handle(new SubmitAnswerInput(1, 1, "Nobody Withthisname"), now);
            times.Add(watch.Elapsed.TotalMilliseconds);
        }

        Report("Engine: one Hard answer (validate + state change)", times);
        Assert.True(Percentile(times, 95) < 50);
    }

    private static List<double> Measure(Action action)
    {
        action(); // warm-up
        var times = new List<double>(Runs);
        for (var i = 0; i < Runs; i++)
        {
            var watch = Stopwatch.StartNew();
            action();
            times.Add(watch.Elapsed.TotalMilliseconds);
        }

        return times;
    }

    private static double Percentile(List<double> values, int percentile)
    {
        var sorted = values.Order().ToList();
        return sorted[Math.Min(sorted.Count - 1, (int)Math.Ceiling(percentile / 100.0 * sorted.Count) - 1)];
    }

    private void Report(string what, List<double> times) =>
        output.WriteLine(FormattableString.Invariant(
            $"PERF {what}: median {Percentile(times, 50):F2} ms, p95 {Percentile(times, 95):F2} ms, p99 {Percentile(times, 99):F2} ms, max {times.Max():F2} ms ({times.Count} runs)"));

    private sealed class FixedProvider(PlayerIndex index) : IPlayerIndexProvider
    {
        public PlayerIndex Current => index;

        public Task<PlayerIndex> ReloadAsync(CancellationToken cancellationToken = default) => Task.FromResult(index);
    }
}
