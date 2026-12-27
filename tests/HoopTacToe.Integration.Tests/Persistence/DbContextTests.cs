using HoopTacToe.Application.Abstractions.Persistence;
using HoopTacToe.Application.Security;
using HoopTacToe.Domain.Entities;
using HoopTacToe.Persistence;
using HoopTacToe.Persistence.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace HoopTacToe.Integration.Tests.Persistence;

[Collection(SqlServerCollection.Name)]
public class DbContextTests(SqlServerFixture fixture)
{
    [Fact]
    [Trait("Category", "NFR-K1")]
    public async Task Migration_SeedsAdminRole()
    {
        await using var database = await fixture.CreateDatabaseAsync();
        await using var scope = database.CreateScope();
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<int>>>();

        Assert.True(await roles.RoleExistsAsync(Roles.Admin));
    }

    [Fact]
    public async Task SaveChanges_SetsCreatedAndUpdatedTimestamps()
    {
        await using var database = await fixture.CreateDatabaseAsync();
        var createdAt = database.Clock.UtcNow;

        await using (var scope = database.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<HoopTacToeDbContext>();
            db.Teams.Add(NewTeam("LAL"));
            await db.SaveChangesAsync();
        }

        database.Clock.Advance(TimeSpan.FromMinutes(5));

        await using (var scope = database.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<HoopTacToeDbContext>();
            var team = await db.Teams.SingleAsync();
            Assert.Equal(createdAt, team.CreatedAt);
            Assert.Equal(createdAt, team.UpdatedAt);

            team.Name = "Los Angeles Lakers (renamed)";
            await db.SaveChangesAsync();
        }

        await using (var scope = database.CreateScope())
        {
            var team = await scope.ServiceProvider.GetRequiredService<HoopTacToeDbContext>().Teams.SingleAsync();
            Assert.Equal(createdAt, team.CreatedAt);
            Assert.Equal(createdAt.AddMinutes(5), team.UpdatedAt);
        }
    }

    [Fact]
    public async Task Remove_SoftDeletes_AndQueryFilterHidesRow()
    {
        await using var database = await fixture.CreateDatabaseAsync();

        await using (var scope = database.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<HoopTacToeDbContext>();
            db.Teams.Add(NewTeam("BOS"));
            await db.SaveChangesAsync();

            db.Teams.Remove(await db.Teams.SingleAsync());
            await db.SaveChangesAsync();
        }

        await using (var scope = database.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<HoopTacToeDbContext>();
            Assert.Empty(await db.Teams.ToListAsync());

            var deleted = await db.Teams.IgnoreQueryFilters().SingleAsync();
            Assert.Equal(database.Clock.UtcNow, deleted.DeletedAt);
        }
    }

    [Fact]
    public async Task UniqueIndex_RejectsDuplicateTeamCode()
    {
        await using var database = await fixture.CreateDatabaseAsync();
        await using var scope = database.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<HoopTacToeDbContext>();

        db.Teams.AddRange(NewTeam("MIA"), NewTeam("MIA"));

        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }

    [Fact]
    public async Task UnitOfWork_Rollback_DiscardsChanges()
    {
        await using var database = await fixture.CreateDatabaseAsync();

        await using (var scope = database.CreateScope())
        {
            var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
            var db = scope.ServiceProvider.GetRequiredService<HoopTacToeDbContext>();

            await using var transaction = await unitOfWork.BeginTransactionAsync();
            db.Teams.Add(NewTeam("CHI"));
            await unitOfWork.SaveChangesAsync();
            await transaction.RollbackAsync();
        }

        await using (var scope = database.CreateScope())
        {
            Assert.Empty(await scope.ServiceProvider.GetRequiredService<HoopTacToeDbContext>().Teams.ToListAsync());
        }
    }

    [Fact]
    public async Task Identity_EnforcesPasswordLengthAndCreatesActiveUser()
    {
        await using var database = await fixture.CreateDatabaseAsync();
        await using var scope = database.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();

        var tooShort = await users.CreateAsync(new AppUser { UserName = "rookie", Email = "rookie@test.local" }, "Ab1!");
        var created = await users.CreateAsync(new AppUser { UserName = "starter", Email = "starter@test.local" }, "Starter#2026");

        Assert.Contains(tooShort.Errors, e => e.Code == nameof(IdentityErrorDescriber.PasswordTooShort));
        Assert.True(created.Succeeded);
        Assert.True((await users.FindByNameAsync("starter"))!.IsActive);
    }

    internal static Team NewTeam(string code) => new() { Code = code, Name = $"Team {code}", Abbreviation = code };
}
