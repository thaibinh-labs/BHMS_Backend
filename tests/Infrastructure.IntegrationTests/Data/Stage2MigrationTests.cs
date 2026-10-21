using BHMS_Backend.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace BHMS_Backend.Infrastructure.IntegrationTests.Data;

public partial class DatabaseConnectivityTests
{
    [TestCase(false)]
    [TestCase(true)]
    public async Task FullStage2MigrationShouldApplyFreshOrPreserveStage1IdentityAndAudit(
        bool upgrade
    )
    {
        var databaseName = "stage2_gate_" + Guid.NewGuid().ToString("N");
        await using var admin = new NpgsqlConnection(_connectionString);
        await admin.OpenAsync();
        await using (var create = new NpgsqlCommand($"CREATE DATABASE \"{databaseName}\"", admin))
        {
            await create.ExecuteNonQueryAsync();
        }
        var connectionString = new NpgsqlConnectionStringBuilder(_connectionString)
        {
            Database = databaseName,
            Pooling = false,
        }.ConnectionString;
        try
        {
            await using var db = CreateRoomContext(connectionString);
            var userId = Guid.CreateVersion7();
            var auditId = Guid.CreateVersion7();
            if (upgrade)
            {
                await db.GetService<IMigrator>().MigrateAsync("20260905040218_GuidEntityKeys");
                await db.Database.ExecuteSqlInterpolatedAsync(
                    $"""
                    INSERT INTO "AspNetUsers" ("Id", "UserName", "NormalizedUserName", "IsActive", "EmailConfirmed", "PhoneNumberConfirmed", "TwoFactorEnabled", "LockoutEnabled", "AccessFailedCount")
                    VALUES ({userId}, 'stage1@local', 'STAGE1@LOCAL', true, false, false, false, false, 0)
                    """
                );
                await db.Database.ExecuteSqlInterpolatedAsync(
                    $"""
                    INSERT INTO "AuditEvents" ("Id", "OccurredAtUtc", "ActorKind", "ActorRolesJson", "ActorCapabilitiesJson", "Action", "ResourceType", "ResourceId", "Outcome", "ChangesJson")
                    VALUES ({auditId}, now(), 'System', '[]'::jsonb, '[]'::jsonb, 'identity.bootstrap_owner', 'User', {userId}, 'Succeeded', '[]'::jsonb)
                    """
                );
            }
            await db.Database.MigrateAsync();
            await db.Database.MigrateAsync();
            (await db.Database.GetPendingMigrationsAsync()).ShouldBeEmpty();
            db.Database.HasPendingModelChanges().ShouldBeFalse();
            var tables = await db
                .Database.SqlQueryRaw<string>(
                    "SELECT table_name AS \"Value\" FROM information_schema.tables WHERE table_schema = 'public'"
                )
                .ToListAsync();
            foreach (
                var table in new[]
                {
                    "Properties",
                    "Buildings",
                    "Floors",
                    "Rooms",
                    "UserPropertyScopes",
                    "UserPropertyGrants",
                }
            )
            {
                tables.ShouldContain(table);
            }
            if (upgrade)
            {
                var user = await db.Users.SingleAsync();
                user.Id.ShouldBe(userId);
                user.UserName.ShouldBe("stage1@local");
                user.IsActive.ShouldBeTrue();
                user.AccessVersion.ShouldNotBe(Guid.Empty);
                var audit = await db.AuditEvents.SingleAsync();
                audit.Id.ShouldBe(auditId);
                audit.ResourceId.ShouldBe(userId);
                audit.Action.ShouldBe("identity.bootstrap_owner");
            }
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
