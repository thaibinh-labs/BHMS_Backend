using BHMS_Backend.Application.Audit;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Domain.Properties;
using BHMS_Backend.Infrastructure.Auditing;
using BHMS_Backend.Infrastructure.Data;
using BHMS_Backend.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;

namespace BHMS_Backend.Infrastructure.IntegrationTests.Data;

public partial class DatabaseConnectivityTests
{
    [Test]
    public async Task IdentityBatchesShouldEnforceContextAndUseOneNarrowQueryPerType()
    {
        var capture = new AuditSqlCapture();
        await using var context = new ApplicationDbContext(
            new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseNpgsql(_connectionString)
                .AddInterceptors(capture)
                .Options
        );
        await context.Database.MigrateAsync();
        var p = Property.Create(
            "AI" + Guid.NewGuid().ToString("N")[..8],
            "Current property",
            null,
            null
        );
        var q = Property.Create(
            "AQ" + Guid.NewGuid().ToString("N")[..8],
            "Other property",
            null,
            null
        );
        context.Properties.AddRange(p, q);
        var building = Building.Create(p.Id, "B1", "Building");
        var floor = Floor.Create(p.Id, building.Id, "F1", "Floor");
        var room = Room.Create(
            p.Id,
            building.Id,
            floor.Id,
            "R1",
            "Room type",
            null,
            Money.Create(0),
            1,
            RoomStatus.Available
        );
        context.Buildings.Add(building);
        context.Floors.Add(floor);
        context.Rooms.Add(room);

        var user = new ApplicationUser { DisplayName = "Inactive target", IsActive = false };
        var blank = new ApplicationUser
        {
            DisplayName = "   ",
            Email = "must-not-appear@example.invalid",
        };
        var role = new ApplicationRole
        {
            Name = "AuditRole" + Guid.NewGuid(),
            DisplayName = "Current role",
            PropertyId = p.Id,
            IsActive = true,
        };
        var shared = new ApplicationRole
        {
            Name = "AuditDefault" + Guid.NewGuid(),
            DisplayName = "Shared role",
            IsDefault = true,
        };
        var protectedRole = new ApplicationRole
        {
            Name = "Owner",
            DisplayName = "Protected",
            IsDefault = true,
            IsProtected = true,
        };
        context.Users.AddRange(user, blank);
        var inactiveRole = new ApplicationRole
        {
            Name = "Inactive" + Guid.NewGuid(),
            DisplayName = "Inactive role",
            PropertyId = p.Id,
            IsActive = false,
        };
        context.Roles.AddRange(role, shared, protectedRole, inactiveRole);
        await context.SaveChangesAsync();
        var membership = new UserPropertyScope(
            user.Id,
            p.Id,
            role.Id,
            user.Id,
            DateTimeOffset.UtcNow
        );
        context.UserPropertyScopes.Add(membership);
        await context.SaveChangesAsync();
        var keys = new HashSet<AuditIdentityKey>
        {
            new("Building", building.Id, p.Id),
            new("Building", building.Id, q.Id),
            new("Floor", floor.Id, p.Id),
            new("Floor", floor.Id, q.Id),
            new("Room", room.Id, p.Id),
            new("Room", room.Id, q.Id),
            new("Role", inactiveRole.Id, p.Id),
            new("Property", p.Id, p.Id),
            new("Property", p.Id, q.Id),
            new("User", user.Id, p.Id),
            new("User", user.Id, q.Id),
            new("User", user.Id, null),
            new("User", blank.Id, null),
            new("User", Guid.NewGuid(), null),
            new("Role", role.Id, p.Id),
            new("Role", role.Id, q.Id),
            new("Role", role.Id, null),
            new("Role", shared.Id, p.Id),
            new("Role", shared.Id, q.Id),
            new("Role", shared.Id, null),
            new("Role", protectedRole.Id, p.Id),
            new("Role", protectedRole.Id, null),
        };
        var store = new AuditReadStore(context, s_mapper);
        capture.Commands.Clear();
        var result = await store.ReadCurrentIdentitiesAsync(
            new(new HashSet<Guid> { p.Id }, keys),
            CancellationToken.None
        );
        capture.Commands.Count.ShouldBe(6);
        result.Resources[new("Building", building.Id, p.Id)].Name.ShouldBe("Building");
        result.Resources[new("Floor", floor.Id, p.Id)].Name.ShouldBe("Floor");
        result.Resources[new("Room", room.Id, p.Id)].ShouldBe(new("R1", null));
        result.Resources[new("Role", inactiveRole.Id, p.Id)].Name.ShouldBe("Inactive role");
        result.Resources.ContainsKey(new("Room", room.Id, q.Id)).ShouldBeFalse();
        capture.Commands.ShouldAllBe(sql =>
            !sql.Contains("PasswordHash") && !sql.Contains("Email") && !sql.Contains("ChangesJson")
        );
        result.Properties[p.Id].Name.ShouldBe("Current property");
        result.Resources[new("User", user.Id, p.Id)].Name.ShouldBe("Inactive target");
        result.Resources.ContainsKey(new("User", user.Id, q.Id)).ShouldBeFalse();
        result.Resources.ContainsKey(new("User", blank.Id, null)).ShouldBeFalse();
        result.Resources.ContainsKey(new("Role", role.Id, q.Id)).ShouldBeFalse();
        result.Resources.ContainsKey(new("Role", role.Id, null)).ShouldBeFalse();
        result.Resources.ContainsKey(new("Role", protectedRole.Id, p.Id)).ShouldBeFalse();
        result.Resources[new("Role", protectedRole.Id, null)].Name.ShouldBe("Protected");
        result.Resources[new("Role", shared.Id, q.Id)].Name.ShouldBe("Shared role");
        result.Resources.ContainsKey(new("Property", p.Id, q.Id)).ShouldBeFalse();
        membership.SetActive(false, user.Id, DateTimeOffset.UtcNow);
        user.DisplayName = "Renamed target";
        await context.SaveChangesAsync();
        result = await store.ReadCurrentIdentitiesAsync(
            new(new HashSet<Guid>(), keys),
            CancellationToken.None
        );
        result.Resources.ContainsKey(new("User", user.Id, p.Id)).ShouldBeFalse();
        result.Resources[new("User", user.Id, null)].Name.ShouldBe("Renamed target");
        capture.Commands.Clear();
        await store.ReadCurrentIdentitiesAsync(
            new(new HashSet<Guid>(), new HashSet<AuditIdentityKey>()),
            CancellationToken.None
        );
        capture.Commands.ShouldBeEmpty();
    }
}
