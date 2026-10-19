using BHMS_Backend.Domain.Constants;
using BHMS_Backend.Domain.Properties;
using BHMS_Backend.Infrastructure.Data;
using BHMS_Backend.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace BHMS_Backend.Application.FunctionalTests.Infrastructure;

public class DatabaseMigrationTests : TestBase
{
    [Test]
    public async Task EntityAndIdentityReferenceColumnsShouldUsePostgreSqlUuid()
    {
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var connection = (NpgsqlConnection)context.Database.GetDbConnection();
        await connection.OpenAsync();

        await using var command = new NpgsqlCommand(
            """
            SELECT "table_name", "column_name", "data_type"
            FROM information_schema.columns
            WHERE "table_schema" = 'public'
              AND ("table_name", "column_name") IN (
                  ('AspNetRoles', 'Id'),
                  ('AspNetUsers', 'Id'),
                  ('AspNetRoleClaims', 'RoleId'),
                  ('AspNetUserClaims', 'UserId'),
                  ('AspNetUserLogins', 'UserId'),
                  ('AspNetUserRoles', 'UserId'),
                  ('AspNetUserRoles', 'RoleId'),
                  ('AspNetUserTokens', 'UserId'),
                  ('RolePermissions', 'RoleId'),
                  ('AuditEvents', 'ActorId'),
                  ('AuditEvents', 'ResourceId'),
                  ('AuditEvents', 'PropertyId'))
            ORDER BY "table_name", "column_name";
            """,
            connection
        );
        await using var reader = await command.ExecuteReaderAsync();
        var columnTypes = new Dictionary<string, string>(StringComparer.Ordinal);
        while (await reader.ReadAsync())
        {
            columnTypes[$"{reader.GetString(0)}.{reader.GetString(1)}"] = reader.GetString(2);
        }

        columnTypes.Count.ShouldBe(12);
        columnTypes.Values.ShouldAllBe(dataType => dataType == "uuid");
    }

    [Test]
    public async Task DatabaseShouldMatchLatestCommittedMigration()
    {
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var committedMigrations = context.Database.GetMigrations().ToArray();
        var appliedMigrations = (await context.Database.GetAppliedMigrationsAsync()).ToArray();
        var pendingMigrations = await context.Database.GetPendingMigrationsAsync();

        committedMigrations.ShouldNotBeEmpty();
        appliedMigrations.ShouldBe(committedMigrations);
        pendingMigrations.ShouldBeEmpty();
        context.Database.HasPendingModelChanges().ShouldBeFalse();
    }

    [Test]
    public async Task RestartShouldPreserveDataAndKeepSeedIdempotent()
    {
        const string email = "migration-persistence@local";
        var property = Property.Create("RESTART-HIERARCHY", "Restart property");
        var building = Building.Create(property.Id, "B", "Restart Building");
        var floor = Floor.Create(property.Id, building.Id, "F", "Restart Floor", 1);

        await using (var firstFactory = new WebApiFactory(FunctionalTestSetup.ConnectionString))
        {
            using var firstScope = firstFactory.Services.CreateScope();
            var userManager = firstScope.ServiceProvider.GetRequiredService<
                UserManager<ApplicationUser>
            >();

            var result = await userManager.CreateAsync(
                new ApplicationUser { UserName = email, Email = email },
                "MigrationTest1234!"
            );

            result.Succeeded.ShouldBeTrue();
            var firstContext =
                firstScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            firstContext.Properties.Add(property);
            firstContext.Buildings.Add(building);
            firstContext.Floors.Add(floor);
            await firstContext.SaveChangesAsync();
        }

        await using (var restartedFactory = new WebApiFactory(FunctionalTestSetup.ConnectionString))
        {
            using var restartedScope = restartedFactory.Services.CreateScope();
            var context = restartedScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var roleManager = restartedScope.ServiceProvider.GetRequiredService<
                RoleManager<ApplicationRole>
            >();

            (
                await context.Users.SingleOrDefaultAsync(user => user.Email == email)
            ).ShouldNotBeNull();
            (await context.Buildings.SingleAsync()).Id.ShouldBe(building.Id);
            (await context.Floors.SingleAsync()).Id.ShouldBe(floor.Id);
            (await context.Floors.SingleAsync()).Version.ShouldBe(floor.Version);
            var roleNames = await roleManager
                .Roles.Where(role => role.Name != null)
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

        string[] migrationsBeforeReset;
        using (var historyScope = FunctionalTestSetup.ScopeFactory.CreateScope())
        {
            var historyContext =
                historyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            migrationsBeforeReset = (
                await historyContext.Database.GetAppliedMigrationsAsync()
            ).ToArray();
        }

        await FunctionalTestSetup.DbResetter!.ResetAsync();

        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        (await context.Users.CountAsync()).ShouldBe(0);
        migrationsBeforeReset.ShouldNotBeEmpty();
        (await context.Database.GetAppliedMigrationsAsync()).ShouldBe(migrationsBeforeReset);
    }
}
