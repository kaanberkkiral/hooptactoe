using HoopTacToe.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HoopTacToe.Persistence.Configurations;

internal sealed class TeamConfiguration : BaseEntityConfiguration<Team>
{
    protected override void ConfigureEntity(EntityTypeBuilder<Team> builder)
    {
        builder.Property(t => t.Code).HasMaxLength(3).IsUnicode(false).IsRequired();
        builder.Property(t => t.Name).HasMaxLength(64).IsRequired();
        builder.Property(t => t.Abbreviation).HasMaxLength(3).IsUnicode(false).IsRequired();

        builder.HasIndex(t => t.Code).IsUnique();
    }
}

internal sealed class TeamAliasConfiguration : BaseEntityConfiguration<TeamAlias>
{
    protected override void ConfigureEntity(EntityTypeBuilder<TeamAlias> builder)
    {
        builder.Property(a => a.BbrefCode).HasMaxLength(3).IsUnicode(false).IsRequired();
        builder.Property(a => a.HistoricalName).HasMaxLength(64).IsRequired();

        builder.HasOne(a => a.Team)
            .WithMany(t => t.Aliases)
            .HasForeignKey(a => a.TeamId)
            .OnDelete(DeleteBehavior.Cascade);

        // Each Basketball-Reference code maps to exactly one franchise (upsert key of the importer).
        builder.HasIndex(a => a.BbrefCode).IsUnique();
    }
}
