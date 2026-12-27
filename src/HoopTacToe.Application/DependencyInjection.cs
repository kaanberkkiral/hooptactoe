using HoopTacToe.Application.Accounts;
using HoopTacToe.Application.Common;
using HoopTacToe.Application.Demo;
using HoopTacToe.Application.Game;
using HoopTacToe.Application.Matches;
using HoopTacToe.Application.Players;
using HoopTacToe.Application.Ratings;
using HoopTacToe.Application.Sync;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace HoopTacToe.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddOptions<GameOptions>().Bind(configuration.GetSection(GameOptions.SectionName)).ValidateOnStart();
        services.AddSingleton<IValidateOptions<GameOptions>>(new RulesValidator<GameOptions>(o => o.Validate()));
        services.AddOptions<RatingOptions>().Bind(configuration.GetSection(RatingOptions.SectionName)).ValidateOnStart();
        services.AddSingleton<IValidateOptions<RatingOptions>>(new RulesValidator<RatingOptions>(o => o.Validate()));
        services.AddOptions<AccountOptions>().Bind(configuration.GetSection(AccountOptions.SectionName)).ValidateOnStart();
        services.AddSingleton<IValidateOptions<AccountOptions>>(new RulesValidator<AccountOptions>(o => o.Validate()));
        services.AddOptions<PasswordResetOptions>().Bind(configuration.GetSection(PasswordResetOptions.SectionName)).ValidateOnStart();
        services.AddSingleton<IValidateOptions<PasswordResetOptions>>(new RulesValidator<PasswordResetOptions>(o => o.Validate()));
        services.AddOptions<MatchmakingOptions>().Bind(configuration.GetSection(MatchmakingOptions.SectionName)).ValidateOnStart();
        services.AddSingleton<IValidateOptions<MatchmakingOptions>>(new RulesValidator<MatchmakingOptions>(o => o.Validate()));
        services.AddOptions<DataSyncOptions>().Bind(configuration.GetSection(DataSyncOptions.SectionName)).ValidateOnStart();
        services.AddSingleton<IValidateOptions<DataSyncOptions>>(new RulesValidator<DataSyncOptions>(o => o.Validate()));
        services.AddOptions<DemoSeedOptions>().Bind(configuration.GetSection(DemoSeedOptions.SectionName)).ValidateOnStart();
        services.AddSingleton<IValidateOptions<DemoSeedOptions>>(new RulesValidator<DemoSeedOptions>(o => o.Validate()));

        services.AddSingleton<IPlayerIndexProvider, PlayerIndexProvider>();
        services.AddSingleton<IOptionBuilder, OptionBuilder>();
        services.AddSingleton<IGridGenerator, GridGenerator>();
        services.AddSingleton<IAnswerValidator, AnswerValidator>();
        services.AddSingleton<IRatingService, RatingService>();
        services.AddSingleton<IPlayerSearchService, PlayerSearchService>();

        services.AddSingleton<MatchFactory>();
        services.AddSingleton<IMatchResultService, MatchResultService>();
        services.AddSingleton<MatchRegistry>();
        services.AddSingleton<IMatchRegistry>(sp => sp.GetRequiredService<MatchRegistry>());
        services.AddSingleton<IActiveMatchLookup>(sp => sp.GetRequiredService<MatchRegistry>());
        services.AddSingleton<IMatchmakingService, MatchmakingService>();
        services.AddSingleton<IDataSyncService, DataSyncService>();
        services.AddSingleton<IDemoSeedService, DemoSeedService>();

        services.AddScoped<BannedEmails>();
        services.AddScoped<AccountRemover>();
        services.AddScoped<IAccountService, AccountService>();
        services.AddScoped<IPasswordResetService, PasswordResetService>();
        services.AddScoped<IUserAdministrationService, UserAdministrationService>();
        services.AddScoped<IProfileService, ProfileService>();
        services.AddScoped<ILeaderboardService, LeaderboardService>();

        return services;
    }
}
