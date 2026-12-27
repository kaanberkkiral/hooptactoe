using HoopTacToe.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HoopTacToe.Persistence.Configurations;

internal sealed class PlayerConfiguration : BaseEntityConfiguration<Player>
{
    protected override void ConfigureEntity(EntityTypeBuilder<Player> builder)
    {
        builder.Property(p => p.BbrefId).HasMaxLength(16).IsUnicode(false).IsRequired();
        builder.Property(p => p.FullName).HasMaxLength(128).IsRequired();
        builder.Property(p => p.NormalizedName).HasMaxLength(128).IsRequired();
        builder.Property(p => p.PhotoUrl).HasMaxLength(512).IsUnicode(false);
        builder.Property(p => p.PhotoAuthor).HasMaxLength(256);
        builder.Property(p => p.PhotoLicense).HasMaxLength(64);
        builder.Property(p => p.PhotoLicenseUrl).HasMaxLength(256).IsUnicode(false);
        builder.Property(p => p.PhotoSourceUrl).HasMaxLength(512).IsUnicode(false);

        builder.HasIndex(p => p.BbrefId).IsUnique();
        builder.HasIndex(p => p.NormalizedName);
        builder.HasIndex(p => p.IsWellKnown);
    }
}

internal sealed class PlayerTeamConfiguration : BaseEntityConfiguration<PlayerTeam>
{
    protected override void ConfigureEntity(EntityTypeBuilder<PlayerTeam> builder)
    {
        builder.HasOne(pt => pt.Player)
            .WithMany(p => p.PlayerTeams)
            .HasForeignKey(pt => pt.PlayerId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(pt => pt.Team)
            .WithMany(t => t.PlayerTeams)
            .HasForeignKey(pt => pt.TeamId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(pt => new { pt.PlayerId, pt.TeamId }).IsUnique();
        builder.HasIndex(pt => pt.TeamId);

        builder.ToTable(t => t.HasCheckConstraint("CK_PlayerTeams_Seasons", "[FromSeason] <= [ToSeason]"));
    }
}
