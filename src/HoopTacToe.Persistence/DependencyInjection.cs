using HoopTacToe.Application.Abstractions.Identity;
using HoopTacToe.Application.Abstractions.Persistence;
using HoopTacToe.Persistence.Identity;
using HoopTacToe.Persistence.Interceptors;
using HoopTacToe.Persistence.Repositories;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace HoopTacToe.Persistence;

public static class DependencyInjection
{
    public static IServiceCollection AddPersistence(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddScoped<AuditableEntityInterceptor>();

        // The connection string is read when the context is created, so tests can override configuration.
        // No EnableRetryOnFailure: it forbids the user-initiated transactions IUnitOfWork exposes.
        services.AddDbContext<HoopTacToeDbContext>((sp, options) =>
        {
            var connectionString = sp.GetRequiredService<IConfiguration>().GetConnectionString(ConnectionStringNames.Default)
                ?? throw new InvalidOperationException(
                    $"Connection string '{ConnectionStringNames.Default}' is not configured.");

            options
                .UseSqlServer(connectionString)
                .AddInterceptors(sp.GetRequiredService<AuditableEntityInterceptor>());
        });

        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddScoped<IPlayerRepository, PlayerRepository>();
        services.AddScoped<ITeamRepository, TeamRepository>();
        services.AddScoped<IPlayerTeamRepository, PlayerTeamRepository>();
        services.AddScoped<IMatchRepository, MatchRepository>();
        services.AddScoped<IRatingRepository, RatingRepository>();
        services.AddScoped<ISyncLogRepository, SyncLogRepository>();
        services.AddScoped<IBanRepository, BanRepository>();
        services.AddScoped<IUserAccountStore, UserAccountStore>();
        services.AddScoped<IPasswordResetStore, PasswordResetStore>();
        services.AddDataProtection(); // encrypts the password reset tokens

        // Identity stores only; sign-in and cookie authentication are added by the Web layer.
        services.AddIdentityCore<AppUser>(options =>
            {
                // PROJECT.md §8: password ≥ 8 (length is the only rule; no character classes), lockout after
                // 5 failed attempts for 5 minutes.
                options.Password.RequiredLength = 8;
                options.Password.RequireDigit = false;
                options.Password.RequireLowercase = false;
                options.Password.RequireUppercase = false;
                options.Password.RequireNonAlphanumeric = false;
                options.Password.RequiredUniqueChars = 1;
                options.Lockout.AllowedForNewUsers = true;
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(5);
                options.User.RequireUniqueEmail = true;
                options.Tokens.PasswordResetTokenProvider = PasswordResetTokenProvider.Name;
            })
            .AddRoles<IdentityRole<int>>()
            .AddEntityFrameworkStores<HoopTacToeDbContext>()
            .AddTokenProvider<PasswordResetTokenProvider>(PasswordResetTokenProvider.Name);

        return services;
    }
}
