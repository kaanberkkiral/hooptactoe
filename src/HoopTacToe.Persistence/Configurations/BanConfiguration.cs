using HoopTacToe.Domain.Entities;
using HoopTacToe.Persistence.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HoopTacToe.Persistence.Configurations;

internal sealed class BanConfiguration : BaseEntityConfiguration<Ban>
{
    protected override void ConfigureEntity(EntityTypeBuilder<Ban> builder)
    {
        builder.Property(b => b.UserName).HasMaxLength(256);
        builder.Property(b => b.EmailHash).HasMaxLength(64).IsUnicode(false).IsFixedLength(); // HMAC-SHA256 in hex
        builder.Property(b => b.Reason).HasMaxLength(200);

        builder.HasOne<AppUser>().WithMany().HasForeignKey(b => b.UserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<AppUser>().WithMany().HasForeignKey(b => b.BannedByUserId).OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(b => b.EmailHash).IsUnique();
    }
}
