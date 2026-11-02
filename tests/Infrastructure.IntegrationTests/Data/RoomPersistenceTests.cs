using BHMS_Backend.Domain.Properties;
using BHMS_Backend.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace BHMS_Backend.Infrastructure.IntegrationTests.Data;

public partial class DatabaseConnectivityTests
{
    [Test]
    public async Task RoomConstraintsCompositeKeysIndexesAndXminShouldProtectDatabaseWrites()
    {
        await using var context = CreateRoomContext(_connectionString);
        await context.Database.MigrateAsync();
        var first = Property.Create(Guid.NewGuid().ToString("N"), "First");
        var second = Property.Create(Guid.NewGuid().ToString("N"), "Second");
        var building = Building.Create(first.Id, "B1", "Building");
        var sibling = Building.Create(first.Id, "B2", "Sibling");
        var outside = Building.Create(second.Id, "B", "Outside");
        var floor = Floor.Create(first.Id, building.Id, "F", "Floor");
        var siblingFloor = Floor.Create(first.Id, sibling.Id, "F", "Floor");
        context.Properties.AddRange(first, second);
        context.Buildings.AddRange(building, sibling, outside);
        context.Floors.AddRange(floor, siblingFloor);
        var room = Room.Create(
            first.Id,
            building.Id,
            floor.Id,
            "R",
            "Studio",
            Room.MaximumArea,
            Money.Create(long.MaxValue),
            1,
            RoomStatus.Available
        );
        var direct = Room.Create(
            first.Id,
            null,
            null,
            "DIRECT",
            "Studio",
            null,
            Money.Create(0),
            1,
            RoomStatus.Inactive
        );
        var invalidBranch = Room.Create(
            first.Id,
            outside.Id,
            floor.Id,
            "INVALID",
            "Studio",
            null,
            Money.Create(0),
            1,
            RoomStatus.Available
        );
        context.Rooms.AddRange(room, direct);
        await context.SaveChangesAsync();
        room.Version.ShouldBeGreaterThan(0u);
        var version = room.Version;

        await RejectAsync(
            $"UPDATE \"Rooms\" SET \"BuildingId\" = NULL WHERE \"Id\" = {room.Id}",
            "CK_Rooms_LocationPair"
        );
        await RejectAsync(
            $"UPDATE \"Rooms\" SET \"FloorId\" = NULL WHERE \"Id\" = {room.Id}",
            "CK_Rooms_LocationPair"
        );
        await RejectAsync(
            $"UPDATE \"Rooms\" SET \"PropertyId\" = {second.Id} WHERE \"Id\" = {room.Id}",
            "FK_Rooms_Buildings_PropertyId_BuildingId"
        );
        await RejectAsync(
            $"UPDATE \"Rooms\" SET \"FloorId\" = {siblingFloor.Id} WHERE \"Id\" = {room.Id}",
            "FK_Rooms_Floors_PropertyId_BuildingId_FloorId"
        );
        await RejectAsync(
            $"UPDATE \"Rooms\" SET \"FloorId\" = {Guid.NewGuid()} WHERE \"Id\" = {room.Id}",
            "FK_Rooms_Floors_PropertyId_BuildingId_FloorId"
        );
        await RejectAsync(
            $"UPDATE \"Rooms\" SET \"Capacity\" = 0 WHERE \"Id\" = {room.Id}",
            "CK_Rooms_Capacity"
        );
        await RejectAsync(
            $"UPDATE \"Rooms\" SET \"CurrentRentalAmount\" = -1 WHERE \"Id\" = {room.Id}",
            "CK_Rooms_CurrentRentalAmount"
        );
        await RejectAsync(
            $"UPDATE \"Rooms\" SET \"Area\" = 0 WHERE \"Id\" = {room.Id}",
            "CK_Rooms_Area"
        );
        await RejectAsync(
            $"UPDATE \"Rooms\" SET \"Code\" = ' ' WHERE \"Id\" = {room.Id}",
            "CK_Rooms_Code_NotBlank"
        );
        await RejectAsync(
            $"UPDATE \"Rooms\" SET \"TypeLabel\" = ' ' WHERE \"Id\" = {room.Id}",
            "CK_Rooms_TypeLabel_NotBlank"
        );
        await RejectAsync(
            $"UPDATE \"Rooms\" SET \"Status\" = 'unknown' WHERE \"Id\" = {room.Id}",
            "CK_Rooms_Status"
        );
        await RejectAsync(
            $"DELETE FROM \"Floors\" WHERE \"Id\" = {floor.Id}",
            "FK_Rooms_Floors_PropertyId_BuildingId_FloorId"
        );
        FormattableString normalizedDuplicate =
            $"UPDATE \"Rooms\" SET \"NormalizedCode\" = 'R' WHERE \"Id\" = {direct.Id}";
        await RejectAsync(normalizedDuplicate, "UX_Rooms_PropertyId_NormalizedCode");
        await context.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE \"Rooms\" SET \"TypeLabel\" = 'Changed' WHERE \"Id\" = {room.Id}"
        );
        await context.Entry(room).ReloadAsync();
        room.Version.ShouldNotBe(version);
        room.CurrentRentalPrice.Amount.ShouldBe(long.MaxValue);
        room.Area.ShouldBe(Room.MaximumArea);
        var entity = context.Model.FindEntityType(typeof(Room))!;
        entity.GetForeignKeys().Count().ShouldBe(3);
        entity
            .GetForeignKeys()
            .All(key => key.DeleteBehavior == DeleteBehavior.Restrict)
            .ShouldBeTrue();
        entity.FindProperty(nameof(Room.Version))!.IsConcurrencyToken.ShouldBeTrue();
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            "SELECT indexname FROM pg_indexes WHERE schemaname = 'public' AND tablename = 'Rooms'",
            connection
        );
        await using var reader = await command.ExecuteReaderAsync();
        var indexes = new List<string>();
        while (await reader.ReadAsync())
        {
            indexes.Add(reader.GetString(0));
        }
        indexes.ShouldContain("UX_Rooms_PropertyId_NormalizedCode");
        indexes.ShouldContain("IX_Rooms_PropertyId_Status_NormalizedCode_Id");
        indexes.ShouldContain("IX_Rooms_PropertyId_BuildingId_FloorId");
        indexes.ShouldContain("IX_Rooms_PropertyId_TypeLabel");
        context.Rooms.Add(invalidBranch);
        var branch = await Should.ThrowAsync<DbUpdateException>(() => context.SaveChangesAsync());
        ((PostgresException)branch.InnerException!).ConstraintName.ShouldBe(
            "FK_Rooms_Buildings_PropertyId_BuildingId"
        );

        async Task RejectAsync(FormattableString sql, string constraint)
        {
            var error = await Should.ThrowAsync<PostgresException>(() =>
                context.Database.ExecuteSqlInterpolatedAsync(sql)
            );
            error.ConstraintName.ShouldBe(constraint);
        }
    }

    [TestCase(0)]
    [TestCase(1)]
    public async Task RoomPropertyAndBuildingReferencesShouldRestrictParentDeletion(int depth)
    {
        await using var db = CreateRoomContext(_connectionString);
        await db.Database.MigrateAsync();
        var property = Property.Create(Guid.NewGuid().ToString("N"), "Property");
        db.Properties.Add(property);
        Building? building = null;
        Floor? floor = null;
        if (depth == 1)
        {
            building = Building.Create(property.Id, "B", "Building");
            db.Buildings.Add(building);
            floor = Floor.Create(property.Id, building.Id, "F", "Floor");
            db.Floors.Add(floor);
        }
        db.Rooms.Add(
            Room.Create(
                property.Id,
                building?.Id,
                floor?.Id,
                "R",
                "Studio",
                null,
                Money.Create(0),
                1,
                RoomStatus.Inactive
            )
        );
        await db.SaveChangesAsync();
        var error = await Should.ThrowAsync<PostgresException>(() =>
            depth == 0
                ? db.Database.ExecuteSqlInterpolatedAsync(
                    $"DELETE FROM \"Properties\" WHERE \"Id\" = {property.Id}"
                )
                : db.Database.ExecuteSqlInterpolatedAsync(
                    $"DELETE FROM \"Buildings\" WHERE \"Id\" = {building!.Id}"
                )
        );
        if (depth == 0)
        {
            error.ConstraintName.ShouldBe("FK_Rooms_Properties_PropertyId");
        }
        else
        {
            // Both the Floor and Room restrict deleting the selected Building.
            new[]
            {
                "FK_Rooms_Buildings_PropertyId_BuildingId",
                "FK_Floors_Buildings_PropertyId_BuildingId",
            }.ShouldContain(error.ConstraintName);
        }
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task RoomMigrationShouldApplyFreshOrUpgradeAndPreserveDataOnReapplyAndRestart(
        bool upgrade
    )
    {
        var databaseName = "room_migration_" + Guid.NewGuid().ToString("N");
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
            Guid propertyId;
            Guid buildingId;
            Guid floorId;
            Guid roomId;
            await using (var db = CreateRoomContext(connectionString))
            {
                if (upgrade)
                {
                    var migrations = db.Database.GetMigrations().ToArray();
                    var roomIndex = Array.FindIndex(
                        migrations,
                        name =>
                            name.EndsWith("_RequirePairedRoomLocation", StringComparison.Ordinal)
                    );
                    await db.GetService<IMigrator>().MigrateAsync(migrations[roomIndex - 1]);
                }
                else
                {
                    await db.Database.MigrateAsync();
                }
                var property = Property.Create("UPGRADE", "Preserved property");
                var building = Building.Create(property.Id, "B", "Preserved building");
                var floor = Floor.Create(property.Id, building.Id, "F", "Preserved floor");
                db.Properties.Add(property);
                db.Buildings.Add(building);
                db.Floors.Add(floor);
                await db.SaveChangesAsync();
                propertyId = property.Id;
                buildingId = building.Id;
                floorId = floor.Id;
                var room = Room.Create(
                    property.Id,
                    building.Id,
                    floor.Id,
                    "R",
                    "Studio",
                    null,
                    Money.Create(0),
                    1,
                    RoomStatus.Available
                );
                db.Rooms.Add(room);
                await db.SaveChangesAsync();
                roomId = room.Id;
                await db.Database.MigrateAsync();
                await db.Database.MigrateAsync();
            }
            await using var restarted = CreateRoomContext(connectionString);
            (await restarted.Properties.SingleAsync()).Id.ShouldBe(propertyId);
            (await restarted.Buildings.SingleAsync()).Id.ShouldBe(buildingId);
            (await restarted.Floors.SingleAsync()).Id.ShouldBe(floorId);
            (await restarted.Rooms.SingleAsync()).Id.ShouldBe(roomId);
            (await restarted.Rooms.SingleAsync()).Version.ShouldBeGreaterThan(0u);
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

    [Test]
    public async Task PairedRoomMigrationShouldRejectHalfPairWithoutConversionAndSupportRollback()
    {
        var databaseName = "room_pair_migration_" + Guid.NewGuid().ToString("N");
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
            var migrations = db.Database.GetMigrations().ToArray();
            var pairIndex = Array.FindIndex(
                migrations,
                name => name.EndsWith("_RequirePairedRoomLocation", StringComparison.Ordinal)
            );
            pairIndex.ShouldBeGreaterThan(0);
            var previous = migrations[pairIndex - 1];
            var migrator = db.GetService<IMigrator>();
            await migrator.MigrateAsync(previous);
            var property = Property.Create("PAIR-UPGRADE", "Property");
            var building = Building.Create(property.Id, "B", "Building");
            var floor = Floor.Create(property.Id, building.Id, "F", "Floor");
            var room = Room.Create(
                property.Id,
                building.Id,
                floor.Id,
                "R",
                "Studio",
                null,
                Money.Create(0),
                1,
                RoomStatus.Inactive
            );
            db.Properties.Add(property);
            db.Buildings.Add(building);
            db.Floors.Add(floor);
            db.Rooms.Add(room);
            await db.SaveChangesAsync();
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE \"Rooms\" SET \"FloorId\" = NULL WHERE \"Id\" = {room.Id}"
            );
            var before = await db.Rooms.AsNoTracking().SingleAsync();
            var failure = await Should.ThrowAsync<PostgresException>(() =>
                db.Database.MigrateAsync()
            );
            failure.SqlState.ShouldBe(PostgresErrorCodes.CheckViolation);
            failure.ConstraintName.ShouldBe("CK_Rooms_LocationPair");
            var after = await db.Rooms.AsNoTracking().SingleAsync();
            after.Id.ShouldBe(room.Id);
            after.Code.Value.ShouldBe("R");
            after.BuildingId.ShouldBe(building.Id);
            after.FloorId.ShouldBeNull();
            after.Version.ShouldBe(before.Version);
            (await db.Database.GetAppliedMigrationsAsync()).ShouldNotContain(migrations[pairIndex]);

            // Only this isolated test repairs its fixture; the migration never normalizes locations.
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE \"Rooms\" SET \"FloorId\" = {floor.Id} WHERE \"Id\" = {room.Id}"
            );
            await db.Database.MigrateAsync();
            await migrator.MigrateAsync(previous);
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE \"Rooms\" SET \"FloorId\" = NULL WHERE \"Id\" = {room.Id}"
            );
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE \"Rooms\" SET \"FloorId\" = {floor.Id} WHERE \"Id\" = {room.Id}"
            );
            await db.Database.MigrateAsync();
            (await db.Database.GetPendingMigrationsAsync()).ShouldBeEmpty();
            (await db.Rooms.AsNoTracking().SingleAsync()).FloorId.ShouldBe(floor.Id);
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

    private static ApplicationDbContext CreateRoomContext(string connectionString) =>
        new(
            new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(connectionString).Options
        );
}
