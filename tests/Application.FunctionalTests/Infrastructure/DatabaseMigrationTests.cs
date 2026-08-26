using BHMS_Backend.Domain.Constants;
using BHMS_Backend.Infrastructure.Data;
using BHMS_Backend.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BHMS_Backend.Application.FunctionalTests.Infrastructure;

public class DatabaseMigrationTests : TestBase
{
    [Test]
    public async Task DatabaseShouldMatchLatestCommittedMigration()
    {
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var appliedMigrations = await context.Database.GetAppliedMigrationsAsync();
        var pendingMigrations = await context.Database.GetPendingMigrationsAsync();

        appliedMigrations.Count().ShouldBe(3);
        appliedMigrations.Last().ShouldEndWith("_CapabilityAuthorization");
        pendingMigrations.ShouldBeEmpty();
        context.Database.HasPendingModelChanges().ShouldBeFalse();
    }

    [Test]
    public async Task RestartShouldPreserveDataAndKeepSeedIdempotent()
    {
        const string email = "migration-persistence@local";

        await using (var firstFactory = new WebApiFactory(FunctionalTestSetup.ConnectionString))
        {
            using var firstScope = firstFactory.Services.CreateScope();
            var userManager = firstScope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

            var result = await userManager.CreateAsync(
                new ApplicationUser { UserName = email, Email = email },
                "MigrationTest1234!");

            result.Succeeded.ShouldBeTrue();
        }

        await using (var restartedFactory = new WebApiFactory(FunctionalTestSetup.ConnectionString))
        {
            using var restartedScope = restartedFactory.Services.CreateScope();
            var context = restartedScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var roleManager = restartedScope.ServiceProvider.GetRequiredService<RoleManager<ApplicationRole>>();

            (await context.Users.SingleOrDefaultAsync(user => user.Email == email)).ShouldNotBeNull();
            var roleNames = await roleManager.Roles
                .Where(role => role.Name != null)
                .Select(role => role.Name!)
                .OrderBy(role => role)
                .ToListAsync();

            foreach (var defaultProfile in Roles.DefaultProfiles)
            {
                roleNames.ShouldContain(defaultProfile);
            }
            (await context.Database.GetPendingMigrationsAsync()).ShouldBeEmpty();
        }
    }

    [Test]
    public async Task ResetShouldClearApplicationDataAndPreserveMigrationHistory()
    {
        await TestApp.RunAsDefaultUserAsync();

        await FunctionalTestSetup.DbResetter!.ResetAsync();

        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        (await context.Users.CountAsync()).ShouldBe(0);
        var appliedMigrations = await context.Database.GetAppliedMigrationsAsync();
        appliedMigrations.Count().ShouldBe(3);
        appliedMigrations.Last().ShouldEndWith("_CapabilityAuthorization");
    }
}
