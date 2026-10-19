using BHMS_Backend.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace BHMS_Backend.Infrastructure.IntegrationTests.Data;

public partial class DatabaseConnectivityTests
{
    [Test]
    public async Task AccountProfileMigrationShouldPreserveLegacyLabelsCredentialsAndUnknownHistory()
    {
        var databaseName = "account_upgrade_" + Guid.NewGuid().ToString("N");
        await using var admin = new NpgsqlConnection(_connectionString);
        await admin.OpenAsync();
        await using (var create = new NpgsqlCommand($"CREATE DATABASE \"{databaseName}\"", admin))
        {
            await create.ExecuteNonQueryAsync();
        }
        var connection = new NpgsqlConnectionStringBuilder(_connectionString)
        {
            Database = databaseName,
            Pooling = false,
        };
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseNpgsql(connection.ConnectionString)
            .Options;
        try
        {
            var loginId = Guid.CreateVersion7();
            var emailId = Guid.CreateVersion7();
            var emptyId = Guid.CreateVersion7();
            var revision = Guid.NewGuid();
            var longLogin = new string('x', 256);
            await using (var context = new ApplicationDbContext(options))
            {
                var migrations = context.Database.GetMigrations().ToArray();
                var profileIndex = Array.FindIndex(
                    migrations,
                    item => item.EndsWith("_UserAccountProfile", StringComparison.Ordinal)
                );
                await context.GetService<IMigrator>().MigrateAsync(migrations[profileIndex - 1]);
                foreach (
                    var (id, name, email) in new (Guid, string?, string?)[]
                    {
                        (loginId, longLogin, "legacy@example.com"),
                        (emailId, null, "email-fallback@example.com"),
                        (emptyId, null, null),
                    }
                )
                {
                    await context.Database.ExecuteSqlInterpolatedAsync(
                        $"""
                        INSERT INTO "AspNetUsers" ("Id", "UserName", "Email", "NormalizedUserName", "IsActive", "AccessVersion",
                            "PasswordHash", "SecurityStamp", "EmailConfirmed", "PhoneNumberConfirmed", "TwoFactorEnabled", "LockoutEnabled", "AccessFailedCount")
                        VALUES ({id}, {name}, {email}, {name}, false, {revision}, 'existing-hash-marker', 'existing-stamp-marker', false, false, false, false, 0)
                        """
                    );
                }
                await context.Database.ExecuteSqlInterpolatedAsync(
                    $"""
                    INSERT INTO "AuditEvents" ("Id", "OccurredAtUtc", "ActorKind", "ActorRolesJson", "ActorCapabilitiesJson",
                        "Action", "ResourceType", "ResourceId", "Outcome", "ChangesJson")
                    VALUES ({Guid.CreateVersion7()}, now(), 'System', '[]'::jsonb, '[]'::jsonb, 'legacy.account.event', 'User', {loginId}, 'Succeeded', '[]'::jsonb)
                    """
                );
                await context.Database.MigrateAsync();
                await context.Database.MigrateAsync();
                var users = await context.Users.AsNoTracking().ToDictionaryAsync(user => user.Id);
                users[loginId].DisplayName.ShouldBe(longLogin);
                users[emailId].DisplayName.ShouldBe("email-fallback@example.com");
                users[emptyId].DisplayName.ShouldBe(emptyId.ToString("D"));
                foreach (var user in users.Values)
                {
                    user.CreatedAtUtc.ShouldBeNull();
                    user.CreatedByUserId.ShouldBeNull();
                    user.LastModifiedAtUtc.ShouldBeNull();
                    user.LastModifiedByUserId.ShouldBeNull();
                    user.AccessVersion.ShouldBe(revision);
                    user.IsActive.ShouldBeFalse();
                    user.PasswordHash.ShouldBe("existing-hash-marker");
                    user.SecurityStamp.ShouldBe("existing-stamp-marker");
                }
                (await context.AuditEvents.CountAsync()).ShouldBe(1);
                await context.GetService<IMigrator>().MigrateAsync(migrations[profileIndex - 1]);
                await context.Database.MigrateAsync();
            }
            await using var restarted = new ApplicationDbContext(options);
            (await restarted.Users.SingleAsync(user => user.Id == loginId)).DisplayName.ShouldBe(
                longLogin
            );
            (await restarted.AuditEvents.CountAsync()).ShouldBe(1);
            (await restarted.Database.GetPendingMigrationsAsync()).ShouldBeEmpty();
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
