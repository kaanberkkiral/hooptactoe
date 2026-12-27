using HoopTacToe.Domain.Entities;
using HoopTacToe.Persistence.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HoopTacToe.Persistence.Configurations;

internal sealed class RatingConfiguration : BaseEntityConfiguration<Rating>
{
    protected override void ConfigureEntity(EntityTypeBuilder<Rating> builder)
    {
        builder.HasOne<AppUser>()
            .WithMany()
            .HasForeignKey(r => r.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(r => new { r.UserId, r.Mode }).IsUnique();
        builder.HasIndex(r => new { r.Mode, r.Points });
    }
}

internal sealed class SyncLogConfiguration : BaseEntityConfiguration<SyncLog>
{
    protected override void ConfigureEntity(EntityTypeBuilder<SyncLog> builder)
    {
        builder.Property(l => l.Error).HasMaxLength(4000);

        builder.HasIndex(l => l.StartedAt);
    }
}
