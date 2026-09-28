using BHMS_Backend.Domain.Constants;
using BHMS_Backend.Domain.Properties;
using BHMS_Backend.Infrastructure.Data;
using BHMS_Backend.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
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
            connection);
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
    public async Task EmptyDatabaseMigrationAndStage1UpgradePreserveExistingIdentityData()
    {
        var databaseName = $"bhms_upgrade_{Guid.NewGuid():N}";
        var adminBuilder = new NpgsqlConnectionStringBuilder(FunctionalTestSetup.ConnectionString)
        {
            Database = "postgres",
        };
        await using (var admin = new NpgsqlConnection(adminBuilder.ConnectionString))
        {
            await admin.OpenAsync();
            await using var create = new NpgsqlCommand($"CREATE DATABASE \"{databaseName}\"", admin);
            await create.ExecuteNonQueryAsync();
        }

        var targetBuilder = new NpgsqlConnectionStringBuilder(FunctionalTestSetup.ConnectionString)
        {
            Database = databaseName,
        };
        try
        {
            var options = new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseNpgsql(targetBuilder.ConnectionString).Options;
            await using var context = new ApplicationDbContext(options);
            await context.Database.MigrateAsync("20260905040218_GuidEntityKeys");

            var user = new ApplicationUser
            {
                UserName = "stage1-preserved@local",
                Email = "stage1-preserved@local",
                IsActive = true,
            };
            context.Users.Add(user);
            await context.SaveChangesAsync();

            await context.Database.MigrateAsync();
            context.ChangeTracker.Clear();

            (await context.Users.CountAsync(item => item.Email == user.Email)).ShouldBe(1);
            (await context.Rooms.CountAsync()).ShouldBe(0);
            (await context.Database.GetPendingMigrationsAsync()).ShouldBeEmpty();
            (await context.Database.GetAppliedMigrationsAsync()).Last()
                .ShouldBe("20260927040211_CreateRoom");
        }
        finally
        {
            await using var admin = new NpgsqlConnection(adminBuilder.ConnectionString);
            await admin.OpenAsync();
            await using var drop = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{databaseName}\" WITH (FORCE)", admin);
            await drop.ExecuteNonQueryAsync();
        }
    }

    [Test]
    public async Task RestartShouldPreserveDataAndKeepSeedIdempotent()
    {
        const string email = "migration-persistence@local";
        Guid propertyId;
        Guid roomId;
        uint propertyVersion;
        uint roomVersion;

        await using (var firstFactory = new WebApiFactory(FunctionalTestSetup.ConnectionString))
        {
            using var firstScope = firstFactory.Services.CreateScope();
            var userManager = firstScope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

            var user = new ApplicationUser { UserName = email, Email = email };
            var result = await userManager.CreateAsync(
                user,
                "MigrationTest1234!");

            result.Succeeded.ShouldBeTrue();
            var context = firstScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var property = Property.Create("MIGRATION-PERSIST", "Migration Persistence");
            var room = Room.Create(property.Id, "R-01", "Studio", null, 250_000, 1);
            propertyId = property.Id;
            roomId = room.Id;
            context.Properties.Add(property);
            context.Rooms.Add(room);
            context.UserPropertyScopes.Add(new UserPropertyScope
            {
                UserId = user.Id,
                PropertyId = property.Id,
                AssignedAtUtc = DateTimeOffset.UtcNow,
                AssignedByUserId = user.Id,
            });
            await context.SaveChangesAsync();
            propertyVersion = property.Version;
            roomVersion = room.Version;
            propertyVersion.ShouldBeGreaterThan(0u);
            roomVersion.ShouldBeGreaterThan(0u);
        }

        await using (var restartedFactory = new WebApiFactory(FunctionalTestSetup.ConnectionString))
        {
            using var restartedScope = restartedFactory.Services.CreateScope();
            var context = restartedScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var roleManager = restartedScope.ServiceProvider.GetRequiredService<RoleManager<ApplicationRole>>();

            (await context.Users.SingleOrDefaultAsync(user => user.Email == email)).ShouldNotBeNull();
            var persistedProperty = await context.Properties.SingleAsync(item => item.Id == propertyId);
            var persistedRoom = await context.Rooms.SingleAsync(item => item.Id == roomId);
            persistedProperty.Version.ShouldBe(propertyVersion);
            persistedRoom.Version.ShouldBe(roomVersion);
            (await context.UserPropertyScopes.AnyAsync(item => item.PropertyId == propertyId
                && item.IsActive)).ShouldBeTrue();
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

        string[] migrationsBeforeReset;
        using (var historyScope = FunctionalTestSetup.ScopeFactory.CreateScope())
        {
            var historyContext = historyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            migrationsBeforeReset = (await historyContext.Database.GetAppliedMigrationsAsync()).ToArray();
        }

        await FunctionalTestSetup.DbResetter!.ResetAsync();

        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        (await context.Users.CountAsync()).ShouldBe(0);
        migrationsBeforeReset.ShouldNotBeEmpty();
        (await context.Database.GetAppliedMigrationsAsync()).ShouldBe(migrationsBeforeReset);
    }
}
