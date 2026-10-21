using BHMS_Backend.Domain.Properties;
using BHMS_Backend.Infrastructure.Data;
using BHMS_Backend.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace BHMS_Backend.Infrastructure.IntegrationTests.Data;

public partial class DatabaseConnectivityTests
{
    [Test]
    public async Task FloorCompositeKeysChecksAndRestrictiveDeletesShouldRejectDatabaseBypass()
    {
        await using var context = new ApplicationDbContext(
            new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(_connectionString).Options
        );
        await context.Database.MigrateAsync();
        var first = Property.Create(Guid.NewGuid().ToString("N"), "First");
        var second = Property.Create(Guid.NewGuid().ToString("N"), "Second");
        var building = Building.Create(first.Id, "B", "Building");
        var floor = Floor.Create(first.Id, building.Id, "F", "Floor");
        context.Properties.AddRange(first, second);
        context.Buildings.Add(building);
        context.Floors.Add(floor);
        await context.SaveChangesAsync();
        floor.Version.ShouldBeGreaterThan(0u);

        var branch = await Should.ThrowAsync<PostgresException>(() =>
            context.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE \"Floors\" SET \"PropertyId\" = {second.Id} WHERE \"Id\" = {floor.Id}"
            )
        );
        branch.ConstraintName.ShouldBe("FK_Floors_Buildings_PropertyId_BuildingId");
        var missingBuilding = await Should.ThrowAsync<PostgresException>(() =>
            context.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE \"Floors\" SET \"BuildingId\" = {Guid.NewGuid()} WHERE \"Id\" = {floor.Id}"
            )
        );
        missingBuilding.ConstraintName.ShouldBe("FK_Floors_Buildings_PropertyId_BuildingId");
        var withoutBuilding = await Should.ThrowAsync<PostgresException>(() =>
            context.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE \"Floors\" SET \"BuildingId\" = NULL WHERE \"Id\" = {floor.Id}"
            )
        );
        withoutBuilding.SqlState.ShouldBe(PostgresErrorCodes.NotNullViolation);
        var order = await Should.ThrowAsync<PostgresException>(() =>
            context.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE \"Floors\" SET \"DisplayOrder\" = -1 WHERE \"Id\" = {floor.Id}"
            )
        );
        order.ConstraintName.ShouldBe("CK_Floors_DisplayOrder");
        var status = await Should.ThrowAsync<PostgresException>(() =>
            context.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE \"Floors\" SET \"Status\" = 'unknown' WHERE \"Id\" = {floor.Id}"
            )
        );
        status.ConstraintName.ShouldBe("CK_Floors_Status");
        var name = await Should.ThrowAsync<PostgresException>(() =>
            context.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE \"Floors\" SET \"Name\" = ' ' WHERE \"Id\" = {floor.Id}"
            )
        );
        name.ConstraintName.ShouldBe("CK_Floors_Name_NotBlank");
        var code = await Should.ThrowAsync<PostgresException>(() =>
            context.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE \"Floors\" SET \"Code\" = ' ' WHERE \"Id\" = {floor.Id}"
            )
        );
        code.ConstraintName.ShouldBe("CK_Floors_Code_NotBlank");
        var deletion = await Should.ThrowAsync<PostgresException>(() =>
            context.Database.ExecuteSqlInterpolatedAsync(
                $"DELETE FROM \"Buildings\" WHERE \"Id\" = {building.Id}"
            )
        );
        deletion.SqlState.ShouldBe(PostgresErrorCodes.ForeignKeyViolation);
        context.Floors.Add(Floor.Create(first.Id, building.Id, " f ", "Duplicate"));
        var duplicate = await Should.ThrowAsync<DbUpdateException>(() =>
            context.SaveChangesAsync()
        );
        ((PostgresException)duplicate.InnerException!).ConstraintName.ShouldBe(
            "UX_Floors_BuildingId_NormalizedCode"
        );
    }

    [TestCase("building.deactivate", "Building")]
    [TestCase("building.reactivate", "Building")]
    [TestCase("floor.deactivate", "Floor")]
    [TestCase("floor.reactivate", "Floor")]
    [TestCase("room.deactivate", "Room")]
    [TestCase("room.reactivate", "Room")]
    public async Task HierarchyLifecycleAuditShouldRequireReasonAndReferenceEvenForDirectSql(
        string action,
        string resourceType
    )
    {
        await using var context = new ApplicationDbContext(
            new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(_connectionString).Options
        );
        await context.Database.MigrateAsync();
        var exception = await Should.ThrowAsync<PostgresException>(() =>
            context.Database.ExecuteSqlInterpolatedAsync(
                $"""
                INSERT INTO "AuditEvents" ("Id", "OccurredAtUtc", "ActorKind", "ActorRolesJson", "ActorCapabilitiesJson",
                    "Action", "ResourceType", "Outcome", "ChangesJson")
                VALUES ({Guid.CreateVersion7()}, now(), 'System', '[]'::jsonb, '[]'::jsonb, {action}, {resourceType}, 'Succeeded', '[]'::jsonb)
                """
            )
        );
        exception.ConstraintName.ShouldBe("CK_AuditEvents_PropertyLifecycleSnapshot");
    }

    [Test]
    public async Task HierarchyMigrationsShouldUpgradeExistingRecordsAndSurviveReapplyAndContextRestart()
    {
        var databaseName = "hierarchy_upgrade_" + Guid.NewGuid().ToString("N");
        await using var admin = new NpgsqlConnection(_connectionString);
        await admin.OpenAsync();
        // Generated identifier contains only a fixed prefix and hexadecimal digits.
        await using (var create = new NpgsqlCommand($"CREATE DATABASE \"{databaseName}\"", admin))
        {
            await create.ExecuteNonQueryAsync();
        }
        var builder = new NpgsqlConnectionStringBuilder(_connectionString)
        {
            Database = databaseName,
            Pooling = false,
        };
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseNpgsql(builder.ConnectionString)
            .Options;
        try
        {
            Guid propertyId;
            Guid userId;
            Guid buildingId;
            Guid floorId;
            await using (var before = new ApplicationDbContext(options))
            {
                await before
                    .GetService<IMigrator>()
                    .MigrateAsync("20260930124637_RequirePropertyScopeRole");
                // Seed the old schema directly; the current runtime model includes tables that do not exist yet.
                propertyId = Guid.CreateVersion7();
                userId = Guid.CreateVersion7();
                await before.Database.ExecuteSqlInterpolatedAsync(
                    $"""
                    INSERT INTO "Properties" ("Id", "Code", "NormalizedCode", "Name", "Status", "Created", "LastModified")
                    VALUES ({propertyId}, 'UPGRADE', 'UPGRADE', 'Preserved property', 'active', now(), now())
                    """
                );
                await before.Database.ExecuteSqlInterpolatedAsync(
                    $"""
                    INSERT INTO "AspNetUsers" ("Id", "UserName", "NormalizedUserName", "IsActive", "AccessVersion",
                        "EmailConfirmed", "PhoneNumberConfirmed", "TwoFactorEnabled", "LockoutEnabled", "AccessFailedCount")
                    VALUES ({userId}, 'upgrade@local', 'UPGRADE@LOCAL', true, {Guid.NewGuid()}, false, false, false, false, 0)
                    """
                );
                await before.Database.MigrateAsync();
                await before.Database.MigrateAsync();
                (await before.Properties.SingleAsync()).Name.ShouldBe("Preserved property");
                (await before.Users.SingleAsync()).Id.ShouldBe(userId);
                var building = Building.Create(propertyId, "B", "Building");
                var floor = Floor.Create(propertyId, building.Id, "F", "Floor", 1);
                before.Buildings.Add(building);
                before.Floors.Add(floor);
                await before.SaveChangesAsync();
                buildingId = building.Id;
                floorId = floor.Id;
            }
            await using var restarted = new ApplicationDbContext(options);
            (await restarted.Buildings.SingleAsync()).Id.ShouldBe(buildingId);
            (await restarted.Floors.SingleAsync()).Id.ShouldBe(floorId);
            (await restarted.Users.SingleAsync()).Id.ShouldBe(userId);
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
