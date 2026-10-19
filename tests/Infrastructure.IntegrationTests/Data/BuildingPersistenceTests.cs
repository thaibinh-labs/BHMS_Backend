using BHMS_Backend.Domain.Properties;
using BHMS_Backend.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace BHMS_Backend.Infrastructure.IntegrationTests.Data;

public partial class DatabaseConnectivityTests
{
    [Test]
    public async Task BuildingConstraintsShouldRejectDirectBypassAndRestrictParentDeletion()
    {
        await using var context = new ApplicationDbContext(
            new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(_connectionString).Options
        );
        await context.Database.MigrateAsync();
        var property = Property.Create(Guid.NewGuid().ToString("N"), "Property");
        var building = Building.Create(property.Id, "b", "Block");
        context.Properties.Add(property);
        context.Buildings.Add(building);
        await context.SaveChangesAsync();
        building.Version.ShouldBeGreaterThan(0u);

        var status = await Should.ThrowAsync<PostgresException>(() =>
            context.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE \"Buildings\" SET \"Status\" = 'unknown' WHERE \"Id\" = {building.Id}"
            )
        );
        status.ConstraintName.ShouldBe("CK_Buildings_Status");
        var name = await Should.ThrowAsync<PostgresException>(() =>
            context.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE \"Buildings\" SET \"Name\" = ' ' WHERE \"Id\" = {building.Id}"
            )
        );
        name.ConstraintName.ShouldBe("CK_Buildings_Name_NotBlank");
        var code = await Should.ThrowAsync<PostgresException>(() =>
            context.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE \"Buildings\" SET \"NormalizedCode\" = ' ' WHERE \"Id\" = {building.Id}"
            )
        );
        code.ConstraintName.ShouldBe("CK_Buildings_Code_NotBlank");
        var parent = await Should.ThrowAsync<PostgresException>(() =>
            context.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE \"Buildings\" SET \"PropertyId\" = {Guid.NewGuid()} WHERE \"Id\" = {building.Id}"
            )
        );
        parent.ConstraintName.ShouldBe("FK_Buildings_Properties_PropertyId");
        var deletion = await Should.ThrowAsync<PostgresException>(() =>
            context.Database.ExecuteSqlInterpolatedAsync(
                $"DELETE FROM \"Properties\" WHERE \"Id\" = {property.Id}"
            )
        );
        deletion.SqlState.ShouldBe(PostgresErrorCodes.ForeignKeyViolation);
        context.Buildings.Add(Building.Create(property.Id, " B ", "Duplicate"));
        var duplicate = await Should.ThrowAsync<DbUpdateException>(() =>
            context.SaveChangesAsync()
        );
        ((PostgresException)duplicate.InnerException!).ConstraintName.ShouldBe(
            "UX_Buildings_PropertyId_NormalizedCode"
        );
    }
}
