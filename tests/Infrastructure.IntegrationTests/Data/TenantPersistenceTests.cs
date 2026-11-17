using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Domain.Properties;
using BHMS_Backend.Domain.Tenants;
using BHMS_Backend.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace BHMS_Backend.Infrastructure.IntegrationTests.Data;

public partial class DatabaseConnectivityTests
{
    [Test]
    public async Task AddTenantsMigrationShouldApplyRevertAndReapplyOnARoomDatabase()
    {
        var databaseName = "tenants_gate_" + Guid.NewGuid().ToString("N");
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
            var migrator = db.GetService<IMigrator>();
            await migrator.MigrateAsync("20261112094530_AuditTruncateGuard");
            var property = Property.Create("TENANT-MIG", "Before tenants");
            db.Properties.Add(property);
            await db.SaveChangesAsync();

            await db.Database.MigrateAsync();
            (await db.Database.GetPendingMigrationsAsync()).ShouldBeEmpty();
            db.Database.HasPendingModelChanges().ShouldBeFalse();
            await migrator.MigrateAsync("20261112094530_AuditTruncateGuard");
            (await TablesAsync(db)).ShouldNotContain("Tenants");
            await db.Database.MigrateAsync();
            var tables = await TablesAsync(db);
            tables.ShouldContain("Tenants");
            tables.ShouldContain("TenantPropertyLinks");
            (await db.Properties.AsNoTracking().SingleAsync()).Id.ShouldBe(property.Id);
        }
        finally
        {
            NpgsqlConnection.ClearAllPools();
            await using var drop = new NpgsqlCommand(
                $"DROP DATABASE IF EXISTS \"{databaseName}\" WITH (FORCE)",
                admin
            );
            await drop.ExecuteNonQueryAsync();
        }

        static Task<List<string>> TablesAsync(ApplicationDbContext context) =>
            context
                .Database.SqlQueryRaw<string>(
                    "SELECT table_name AS \"Value\" FROM information_schema.tables WHERE table_schema = 'public'"
                )
                .ToListAsync();
    }

    [Test]
    public async Task TenantDocumentNumberShouldBeUniqueAcrossTheScopeIncludingInactive()
    {
        await using var context = CreateRoomContext(_connectionString);
        await context.Database.MigrateAsync();
        var first = Property.Create(Guid.NewGuid().ToString("N"), "First");
        var second = Property.Create(Guid.NewGuid().ToString("N"), "Second");
        context.Properties.AddRange(first, second);
        var number = "0" + Guid.NewGuid().ToString("N");
        var now = DateTimeOffset.UtcNow;
        var holder = Tenant.Create(
            first.Id,
            new TenantProfile("Nguyễn Văn An", Phone: "0901 234 567"),
            EmergencyContact.Create("Mẹ", "Mẹ", null, "me@example.vn"),
            IdentityDocument.Create(IdentityDocumentType.Cccd, number, null, null),
            now
        );
        var withoutDocumentA = Tenant.Create(second.Id, new TenantProfile("A"), null, null, now);
        var withoutDocumentB = Tenant.Create(second.Id, new TenantProfile("B"), null, null, now);
        context.Tenants.AddRange(holder, withoutDocumentA, withoutDocumentB);
        await context.SaveChangesAsync();
        holder.Version.ShouldBeGreaterThan(0u);

        context.ChangeTracker.Clear();
        var loaded = await context
            .Tenants.AsNoTracking()
            .Include(tenant => tenant.PropertyLinks)
            .SingleAsync(tenant => tenant.Id == holder.Id);
        loaded.FullName.ShouldBe("Nguyễn Văn An");
        loaded.NormalizedFullName.ShouldBe("NGUYEN VAN AN");
        loaded.NormalizedPhone.ShouldBe("0901234567");
        loaded.EmergencyContact!.Email.ShouldBe("me@example.vn");
        loaded.IdentityDocument!.NormalizedNumber.ShouldBe(number.ToUpperInvariant());
        loaded.PropertyLinks.ShouldHaveSingleItem().PropertyId.ShouldBe(first.Id);
        (
            await context
                .Tenants.AsNoTracking()
                .SingleAsync(tenant => tenant.Id == withoutDocumentA.Id)
        ).IdentityDocument.ShouldBeNull();

        await context.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE \"Tenants\" SET \"Status\" = 'inactive' WHERE \"Id\" = {holder.Id}"
        );
        var duplicate = Tenant.Create(
            second.Id,
            new TenantProfile("Other"),
            null,
            IdentityDocument.Create(IdentityDocumentType.Passport, $" {number} ", null, null),
            now
        );
        context.Tenants.Add(duplicate);
        var error = await Should.ThrowAsync<DbUpdateException>(() => context.SaveChangesAsync());
        ((PostgresException)error.InnerException!).ConstraintName.ShouldBe(
            DatabaseConstraintNames.TenantDocumentNumberUnique
        );
        context.ChangeTracker.Clear();

        await RejectAsync(
            $"UPDATE \"Tenants\" SET \"Status\" = 'Active' WHERE \"Id\" = {holder.Id}",
            "CK_Tenants_Status"
        );
        await RejectAsync(
            $"UPDATE \"Tenants\" SET \"Gender\" = 'Male' WHERE \"Id\" = {holder.Id}",
            "CK_Tenants_Gender"
        );
        await RejectAsync(
            $"UPDATE \"Tenants\" SET \"FullName\" = ' ' WHERE \"Id\" = {holder.Id}",
            "CK_Tenants_FullName_NotBlank"
        );
        await RejectAsync(
            $"UPDATE \"Tenants\" SET \"IdentityDocumentType\" = NULL WHERE \"Id\" = {holder.Id}",
            "CK_Tenants_IdentityDocument"
        );
        await RejectAsync(
            $"UPDATE \"Tenants\" SET \"EmergencyContactEmail\" = NULL WHERE \"Id\" = {holder.Id}",
            "CK_Tenants_EmergencyContact"
        );
        await RejectAsync(
            $"""
            INSERT INTO "TenantPropertyLinks" ("Id", "TenantId", "PropertyId", "StartedAt")
            VALUES ({Guid.CreateVersion7()}, {holder.Id}, {first.Id}, now())
            """,
            "UX_TenantPropertyLinks_PropertyId_TenantId_Active"
        );
        await RejectAsync(
            $"UPDATE \"TenantPropertyLinks\" SET \"EndedAt\" = \"StartedAt\" - interval '1 second' WHERE \"TenantId\" = {holder.Id}",
            "CK_TenantPropertyLinks_Period"
        );
        await RejectAsync(
            $"DELETE FROM \"Tenants\" WHERE \"Id\" = {holder.Id}",
            "FK_TenantPropertyLinks_Tenants_TenantId"
        );
        await RejectAsync(
            $"DELETE FROM \"Properties\" WHERE \"Id\" = {first.Id}",
            "FK_TenantPropertyLinks_Properties_PropertyId"
        );
        // An ended link no longer blocks a new active link at the same Property.
        await context.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE \"TenantPropertyLinks\" SET \"EndedAt\" = now() WHERE \"TenantId\" = {holder.Id}"
        );
        await context.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO "TenantPropertyLinks" ("Id", "TenantId", "PropertyId", "StartedAt")
            VALUES ({Guid.CreateVersion7()}, {holder.Id}, {first.Id}, now())
            """
        );
        context
            .Model.FindEntityType(typeof(Tenant))!
            .FindProperty(nameof(Tenant.Version))!
            .IsConcurrencyToken.ShouldBeTrue();

        async Task RejectAsync(FormattableString sql, string constraint)
        {
            var rejected = await Should.ThrowAsync<PostgresException>(() =>
                context.Database.ExecuteSqlInterpolatedAsync(sql)
            );
            rejected.ConstraintName.ShouldBe(constraint);
        }
    }
}
