using HoopTacToe.Application.Abstractions;
using HoopTacToe.Application.Abstractions.Data;
using HoopTacToe.Application.Abstractions.Email;
using HoopTacToe.Infrastructure.Email;
using HoopTacToe.Infrastructure.Hosting;
using HoopTacToe.Infrastructure.Import;
using HoopTacToe.Application.Sync;
using HoopTacToe.Infrastructure.Matching;
using HoopTacToe.Infrastructure.NbaData;
using Microsoft.Extensions.Options;
using HoopTacToe.Infrastructure.Time;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace HoopTacToe.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddSingleton<IClock>(new SystemClock(TimeProvider.System));

        services.AddOptions<DatasetOptions>().Bind(configuration.GetSection(DatasetOptions.SectionName));
        services.AddScoped<IDatasetImporter, DatasetImporter>();

        services.AddSingleton<INameMatcher, FuzzyNameMatcher>();

        // Current-season data: BALLDONTLIE or the nba_api CSV, chosen by DataSync:Source.
        services.AddOptions<BallDontLieOptions>().Bind(configuration.GetSection(BallDontLieOptions.SectionName));
        services.AddOptions<CurrentSeasonCsvOptions>().Bind(configuration.GetSection(CurrentSeasonCsvOptions.SectionName));
        services.AddHttpClient<BallDontLieClient>(client => client.Timeout = TimeSpan.FromSeconds(30));
        services.AddScoped<CsvRosterProvider>();
        services.AddScoped<INbaDataProvider>(sp =>
            sp.GetRequiredService<IOptions<DataSyncOptions>>().Value.Source == "Csv"
                ? sp.GetRequiredService<CsvRosterProvider>()
                : sp.GetRequiredService<BallDontLieClient>());
        services.AddHostedService<DataSyncHostedService>();

        // One instance is both the port of the application and the hosted service that empties the queue.
        services.AddOptions<EmailOptions>().Bind(configuration.GetSection(EmailOptions.SectionName));
        services.AddSingleton<EmailTransport>();
        services.AddSingleton<BackgroundEmailSender>();
        services.AddSingleton<IEmailSender>(sp => sp.GetRequiredService<BackgroundEmailSender>());
        services.AddHostedService(sp => sp.GetRequiredService<BackgroundEmailSender>());

        services.AddHostedService<RunningMatchRecovery>();
        services.AddHostedService<PlayerIndexInitializer>();
        services.AddHostedService<MatchmakingTicker>();
        services.AddHostedService<MatchShutdownService>();

        return services;
    }
}
