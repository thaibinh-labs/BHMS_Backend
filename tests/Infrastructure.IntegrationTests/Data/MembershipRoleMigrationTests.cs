using BHMS_Backend.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace BHMS_Backend.Infrastructure.IntegrationTests.Data;

public partial class DatabaseConnectivityTests
{
    [Test]
    public async Task MembershipRoleMigrationShouldKeepFixedRolesAndRemoveCustomRoles()
    {
        var databaseName = "membership_role_" + Guid.NewGuid().ToString("N");
        await using var admin = new NpgsqlConnection(_connectionString);
        await admin.OpenAsync();
        await using (var create = new NpgsqlCommand($"CREATE DATABASE \"{databaseName}\"", admin))
        {
            await create.ExecuteNonQueryAsync();
        }
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseNpgsql(
                new NpgsqlConnectionStringBuilder(_connectionString)
                {
                    Database = databaseName,
                    Pooling = false,
                }.ConnectionString
            )
            .Options;
        try
        {
            var manager = Guid.CreateVersion7();
            var custom = Guid.CreateVersion7();
            var property = Guid.CreateVersion7();
            var managerUser = Guid.CreateVersion7();
            var customUser = Guid.CreateVersion7();
            await using var context = new ApplicationDbContext(options);
            var migrations = context.Database.GetMigrations().ToArray();
            var before = migrations[
                Array.FindIndex(
                    migrations,
                    item => item.EndsWith("_StoreMembershipRoleByName", StringComparison.Ordinal)
                ) - 1
            ];
            await context.GetService<IMigrator>().MigrateAsync(before);
            await context.Database.ExecuteSqlInterpolatedAsync(
                $"""
                INSERT INTO "Properties" ("Id", "Code", "NormalizedCode", "Name", "Status", "Created", "LastModified")
                VALUES ({property}, 'P', 'P', 'Property', 'active', now(), now());
                INSERT INTO "AspNetRoles" ("Id", "Name", "NormalizedName", "PropertyId", "IsDefault", "IsProtected", "IsActive", "AccessVersion")
                VALUES ({manager}, 'Manager', 'MANAGER', NULL, true, false, true, {Guid.NewGuid()}),
                       ({custom}, 'Custom', 'CUSTOM', {property}, false, false, true, {Guid.NewGuid()});
                INSERT INTO "AspNetUsers" ("Id", "UserName", "NormalizedUserName", "DisplayName", "IsActive", "AccessVersion", "EmailConfirmed", "PhoneNumberConfirmed", "TwoFactorEnabled", "LockoutEnabled", "AccessFailedCount")
                VALUES ({managerUser}, 'manager', 'MANAGER', 'Manager', true, {Guid.NewGuid()}, false, false, false, false, 0),
                       ({customUser}, 'custom', 'CUSTOM', 'Custom', true, {Guid.NewGuid()}, false, false, false, false, 0);
                INSERT INTO "UserPropertyScopes" ("UserId", "PropertyId", "RoleId", "IsActive", "CreatedAtUtc", "CreatedByUserId", "LastModifiedAtUtc", "LastModifiedByUserId")
                VALUES ({managerUser}, {property}, {manager}, true, now(), {managerUser}, now(), {managerUser}),
                       ({customUser}, {property}, {custom}, true, now(), {customUser}, now(), {customUser});
                """
            );

            await context.Database.MigrateAsync();

            var memberships = await context.UserPropertyScopes.AsNoTracking().ToListAsync();
            memberships.Single().UserId.ShouldBe(managerUser);
            memberships.Single().Role.ShouldBe("Manager");
            (await context.Roles.Select(role => role.Id).ToListAsync()).ShouldBe([manager]);

            await context.GetService<IMigrator>().MigrateAsync(before);
            await context.Database.MigrateAsync();
            (await context.UserPropertyScopes.SingleAsync()).Role.ShouldBe("Manager");
        }
        finally
        {
            await using var drop = new NpgsqlCommand(
                $"DROP DATABASE \"{databaseName}\" WITH (FORCE)",
                admin
            );
            await drop.ExecuteNonQueryAsync();
        }
    }
}
