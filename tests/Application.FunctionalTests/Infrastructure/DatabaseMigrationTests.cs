using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Properties.Rooms.Commands.CreateRoom;
using BHMS_Backend.Application.Properties.Rooms.Queries.GetRoom;
using BHMS_Backend.Domain.Constants;
using BHMS_Backend.Domain.Properties;
using BHMS_Backend.Infrastructure.Data;
using BHMS_Backend.Infrastructure.Identity;
using MediatR;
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
        var owner = await TestApp.RunAsOwnerAsync();
        const string email = "migration-persistence@local";
        var property = Property.Create("RESTART-HIERARCHY", "Restart property");
        var building = Building.Create(property.Id, "B", "Restart Building");
        var floor = Floor.Create(property.Id, building.Id, "F", "Restart Floor", 1);
        Guid roomId;
        uint roomVersion;
        Guid userId;
        Guid accessVersion;
        int roleCount;
        int mappingCount;

        await using (var firstFactory = new WebApiFactory(FunctionalTestSetup.ConnectionString))
        {
            using var firstScope = firstFactory.Services.CreateScope();
            var userManager = firstScope.ServiceProvider.GetRequiredService<
                UserManager<ApplicationUser>
            >();

            var user = new ApplicationUser
            {
                UserName = email,
                Email = email,
                IsActive = true,
            };
            userId = user.Id;
            var result = await userManager.CreateAsync(user, "MigrationTest1234!");

            result.Succeeded.ShouldBeTrue();
            var firstContext =
                firstScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            firstContext.Properties.Add(property);
            firstContext.Buildings.Add(building);
            firstContext.Floors.Add(floor);
            await firstContext.SaveChangesAsync();
            var room = (
                await firstScope
                    .ServiceProvider.GetRequiredService<ISender>()
                    .Send(
                        new CreateRoomCommand(
                            property.Id,
                            building.Id,
                            floor.Id,
                            "R",
                            "Studio",
                            null,
                            100,
                            2,
                            "available"
                        )
                    )
            ).ShouldSucceed();
            roomId = room.Id;
            roomVersion = room.Version;
            var manager = await firstContext.Roles.SingleAsync(role => role.Name == Roles.Manager);
            var access = firstScope.ServiceProvider.GetRequiredService<IAccessService>();
            (
                await access.SetUserAccessAsync(
                    owner,
                    user.Id,
                    await access.GetAccessVersionAsync(user.Id),
                    false,
                    [new PropertyAccessAssignment(property.Id, manager.Id, [])]
                )
            ).ShouldSucceed();
            accessVersion = await access.GetAccessVersionAsync(user.Id);
            roleCount = await firstContext.Roles.CountAsync();
            mappingCount = await firstContext.RolePermissions.CountAsync();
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
            (await context.Rooms.SingleAsync()).Id.ShouldBe(roomId);
            (await context.Rooms.SingleAsync()).Version.ShouldBe(roomVersion);
            (await context.Users.SingleAsync(user => user.Id == userId)).AccessVersion.ShouldBe(
                accessVersion
            );
            (
                await context.UserPropertyScopes.SingleAsync(scope => scope.UserId == userId)
            ).PropertyId.ShouldBe(property.Id);
            (await context.Roles.CountAsync()).ShouldBe(roleCount);
            (await context.RolePermissions.CountAsync()).ShouldBe(mappingCount);
            (
                (TestCurrentUser)restartedScope.ServiceProvider.GetRequiredService<IUser>()
            ).OverrideId = userId;
            (
                await restartedScope
                    .ServiceProvider.GetRequiredService<ISender>()
                    .Send(new GetRoomQuery(property.Id, roomId))
            )
                .ShouldSucceed()
                .Version.ShouldBe(roomVersion);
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
