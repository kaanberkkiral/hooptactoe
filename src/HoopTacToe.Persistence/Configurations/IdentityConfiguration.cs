using HoopTacToe.Application.Security;
using HoopTacToe.Persistence.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HoopTacToe.Persistence.Configurations;

internal sealed class AppUserConfiguration : IEntityTypeConfiguration<AppUser>
{
    public void Configure(EntityTypeBuilder<AppUser> builder)
    {
        builder.Property(u => u.IsActive).HasDefaultValue(true);
    }
}

internal sealed class RoleConfiguration : IEntityTypeConfiguration<IdentityRole<int>>
{
    // Fixed values keep the seed stable across migrations.
    private const int AdminRoleId = 1;
    private const string AdminConcurrencyStamp = "7b0a4f62-7f3c-4c56-9a51-0c2e8f8f2a11";

    public void Configure(EntityTypeBuilder<IdentityRole<int>> builder)
    {
        builder.HasData(new IdentityRole<int>
        {
            Id = AdminRoleId,
            Name = Roles.Admin,
            NormalizedName = Roles.Admin.ToUpperInvariant(),
            ConcurrencyStamp = AdminConcurrencyStamp,
        });
    }
}
