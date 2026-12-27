using HoopTacToe.Application.Abstractions;
using HoopTacToe.Application.Game;
using HoopTacToe.Application.Ratings;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace HoopTacToe.Application.Tests;

public class DependencyInjectionTests
{
    [Fact]
    public void AddApplication_ReturnsSameServiceCollection()
    {
        var services = new ServiceCollection();
        var configuration = new ConfigurationBuilder().Build();

        var result = services.AddApplication(configuration);

        Assert.Same(services, result);
    }

    [Fact]
    public void AddApplication_BindsOptionsAndResolvesGameServices()
    {
        using var provider = Provider(new Dictionary<string, string?>
        {
            ["Game:Medium:OptionCount"] = "4",
            ["Game:MinCandidatesPerCell"] = "5",
            ["Rating:WinPoints"] = "25",
        });

        var game = provider.GetRequiredService<IOptions<GameOptions>>().Value;
        Assert.Equal((4, 5, 4), (game.Medium.OptionCount, game.MinCandidatesPerCell, game.Easy.OptionCount));
        Assert.Equal(25, provider.GetRequiredService<IOptions<RatingOptions>>().Value.WinPoints);

        Assert.NotNull(provider.GetRequiredService<IGridGenerator>());
        Assert.NotNull(provider.GetRequiredService<IAnswerValidator>());
        Assert.NotNull(provider.GetRequiredService<IRatingService>());
    }

    [Fact]
    public void InvalidOptions_FailWithEveryBrokenRule()
    {
        using var provider = Provider(new Dictionary<string, string?>
        {
            ["Game:Easy:OptionCount"] = "7",
            ["Game:MinCandidatesPerCell"] = "0",
            ["Rating:Threshold"] = "500",
        });

        var game = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptions<GameOptions>>().Value);
        Assert.Equal(2, game.Failures.Count());
        Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptions<RatingOptions>>().Value);
    }

    private static ServiceProvider Provider(Dictionary<string, string?> settings)
    {
        var services = new ServiceCollection();
        services.AddApplication(new ConfigurationBuilder().AddInMemoryCollection(settings).Build());
        services.AddSingleton<INameMatcher, ExactMatcher>();
        return services.BuildServiceProvider();
    }

    private sealed class ExactMatcher : INameMatcher
    {
        public int Score(string normalizedQuery, string normalizedName) => normalizedQuery == normalizedName ? 100 : 0;
    }
}
