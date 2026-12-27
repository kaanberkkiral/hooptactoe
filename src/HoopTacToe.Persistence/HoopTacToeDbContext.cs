using System.Linq.Expressions;
using HoopTacToe.Domain.Common;
using HoopTacToe.Domain.Entities;
using HoopTacToe.Persistence.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace HoopTacToe.Persistence;

public class HoopTacToeDbContext(DbContextOptions<HoopTacToeDbContext> options)
    : IdentityDbContext<AppUser, IdentityRole<int>, int>(options)
{
    public DbSet<Team> Teams => Set<Team>();

    public DbSet<TeamAlias> TeamAliases => Set<TeamAlias>();

    public DbSet<Player> Players => Set<Player>();

    public DbSet<PlayerTeam> PlayerTeams => Set<PlayerTeam>();

    public DbSet<Match> Matches => Set<Match>();

    public DbSet<MatchParticipant> MatchParticipants => Set<MatchParticipant>();

    public DbSet<BoardTeam> BoardTeams => Set<BoardTeam>();

    public DbSet<Cell> Cells => Set<Cell>();

    public DbSet<QuestionOption> QuestionOptions => Set<QuestionOption>();

    public DbSet<AnswerAttempt> AnswerAttempts => Set<AnswerAttempt>();

    public DbSet<Rating> Ratings => Set<Rating>();

    public DbSet<SyncLog> SyncLogs => Set<SyncLog>();

    public DbSet<Ban> Bans => Set<Ban>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.ApplyConfigurationsFromAssembly(typeof(HoopTacToeDbContext).Assembly);

        // Soft delete: every BaseEntity query skips rows with DeletedAt set (IgnoreQueryFilters() to include them).
        foreach (var entityType in builder.Model.GetEntityTypes()
                     .Where(t => typeof(BaseEntity).IsAssignableFrom(t.ClrType)))
        {
            var entity = Expression.Parameter(entityType.ClrType, "e");
            var notDeleted = Expression.Lambda(
                Expression.Equal(
                    Expression.Property(entity, nameof(BaseEntity.DeletedAt)),
                    Expression.Constant(null, typeof(DateTimeOffset?))),
                entity);

            builder.Entity(entityType.ClrType).HasQueryFilter(notDeleted);
        }
    }
}
