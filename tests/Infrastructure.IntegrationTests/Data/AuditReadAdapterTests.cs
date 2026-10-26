using System.Data.Common;
using BHMS_Backend.Application.Audit;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Infrastructure.Auditing;
using BHMS_Backend.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace BHMS_Backend.Infrastructure.IntegrationTests.Data;

public partial class DatabaseConnectivityTests
{
    [Test]
    public async Task AuditQueriesShouldSeekInPostgresWithoutJsonCountsOrOffsets()
    {
        var capture = new AuditSqlCapture();
        await using var context = new ApplicationDbContext(
            new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseNpgsql(_connectionString)
                .AddInterceptors(capture)
                .Options
        );
        await context.Database.MigrateAsync();
        var property = Guid.NewGuid();
        var actor = Guid.NewGuid();
        var resource = Guid.NewGuid();
        await context.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO "AuditEvents" ("Id", "OccurredAtUtc", "ActorKind", "ActorId", "ActorRolesJson", "ActorCapabilitiesJson", "Action", "ResourceType", "ResourceId", "PropertyId", "Outcome", "ChangesJson")
            SELECT md5(({resource}::text || i::text))::uuid, '2000-01-01T00:00:00.123456Z'::timestamptz, 'User', {actor}, '[]'::jsonb, '[]'::jsonb, 'property.update', 'Property', {resource}, {property}, 'Succeeded', '[]'::jsonb
            FROM generate_series(1, 8) i
            """
        );
        var scope = new PropertyScope(false, new HashSet<Guid> { property });
        var filters = new AuditFilters(
            ResourceType: "Property",
            ResourceId: resource,
            ToUtc: DateTimeOffset.UtcNow,
            Limit: 3
        );
        var store = new AuditReadStore(context, s_mapper);
        capture.Commands.Clear();
        var first = await store.ReadEventsAsync(scope, filters, null, CancellationToken.None);
        var last = first[2];
        var second = await store.ReadEventsAsync(
            scope,
            filters,
            new(1, "events", actor, Guid.NewGuid(), filters, last.Id, last.OccurredAtUtc),
            CancellationToken.None
        );
        first.Take(3).Select(x => x.Id).Intersect(second.Take(3).Select(x => x.Id)).ShouldBeEmpty();

        foreach (
            var sql in capture.Commands.Where(sql =>
                sql.Contains("FROM \"AuditEvents\"", StringComparison.Ordinal)
            )
        )
        {
            sql.ShouldNotContain("ChangesJson");
            sql.ShouldNotContain("ActorRolesJson");
            sql.ShouldNotContain("ActorCapabilitiesJson");
            sql.ShouldNotContain("OFFSET");
            sql.ShouldNotContain("count(");
            sql.ShouldContain("PropertyId");
            sql.ShouldContain("LIMIT");
        }

        capture
            .Commands.Last(sql => sql.Contains("FROM \"AuditEvents\"", StringComparison.Ordinal))
            .ShouldContain(" < ");
        (
            await store.ReadDetailAsync(
                new(false, new HashSet<Guid>()),
                last.Id,
                CancellationToken.None
            )
        ).ShouldBeNull();
    }

    [Test]
    public async Task AuditIndexUpgradeRollbackAndPartialDeploymentRecoveryShouldPreserveEvents()
    {
        var database = "bhms_audit_upgrade_" + Guid.NewGuid().ToString("N");
        await using var admin = new NpgsqlConnection(_connectionString);
        await admin.OpenAsync();
        await using (var create = new NpgsqlCommand($"CREATE DATABASE \"{database}\"", admin))
        {
            await create.ExecuteNonQueryAsync();
        }

        try
        {
            var builder = new NpgsqlConnectionStringBuilder(_connectionString)
            {
                Database = database,
            };
            await using var context = new ApplicationDbContext(
                new DbContextOptionsBuilder<ApplicationDbContext>()
                    .UseNpgsql(builder.ConnectionString)
                    .Options
            );
            var migrator = context.GetService<IMigrator>();
            var migrations = context.Database.GetMigrations().ToArray();
            var previous = migrations[
                Array.FindIndex(
                    migrations,
                    x => x.EndsWith("_AuditReadIndexes", StringComparison.Ordinal)
                ) - 1
            ];
            await migrator.MigrateAsync(previous);
            await context.Database.ExecuteSqlRawAsync(
                """
                INSERT INTO "AuditEvents" ("Id", "OccurredAtUtc", "ActorKind", "ActorRolesJson", "ActorCapabilitiesJson", "Action", "ResourceType", "Outcome", "ChangesJson")
                VALUES (gen_random_uuid(), now(), 'System', '[]', '[]', 'identity.bootstrap_owner', 'User', 'Succeeded', '[]')
                """
            );
            // Simulate a completed first concurrent DDL operation before migration history commits.
            await context.Database.ExecuteSqlRawAsync(
                """
                CREATE INDEX CONCURRENTLY "IX_AuditEvents_ActorId_OccurredAtUtc_Id"
                ON "AuditEvents" ("ActorId", "OccurredAtUtc" DESC, "Id" DESC) WHERE "ActorId" IS NOT NULL
                """
            );
            // The documented uncommitted-migration recovery removes partial replacement indexes.
            await context.Database.ExecuteSqlRawAsync(
                "DROP INDEX CONCURRENTLY \"IX_AuditEvents_ActorId_OccurredAtUtc_Id\""
            );
            await migrator.MigrateAsync();
            await context.Database.MigrateAsync();
            (await context.AuditEvents.CountAsync()).ShouldBe(1);
            var invalid = await context
                .Database.SqlQueryRaw<int>(
                    """
                    SELECT count(*)::integer AS "Value" FROM pg_index i
                    JOIN pg_class c ON c.oid = i.indexrelid WHERE c.relname LIKE 'IX_AuditEvents_%' AND NOT i.indisvalid
                    """
                )
                .SingleAsync();
            invalid.ShouldBe(0);
            await migrator.MigrateAsync(previous);
            (await context.AuditEvents.CountAsync()).ShouldBe(1);
            await migrator.MigrateAsync();
            await Should.ThrowAsync<PostgresException>(() =>
                context.Database.ExecuteSqlRawAsync("DELETE FROM \"AuditEvents\"")
            );
        }
        finally
        {
            await using var drop = new NpgsqlCommand(
                $"DROP DATABASE \"{database}\" WITH (FORCE)",
                admin
            );
            await drop.ExecuteNonQueryAsync();
        }
    }

    private sealed class AuditSqlCapture : DbCommandInterceptor
    {
        public List<string> Commands { get; } = [];

        public List<Guid[]> ActorIdBatches { get; } = [];

        public Action<CancellationToken>? OnActorRead { get; set; }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default
        )
        {
            Commands.Add(command.CommandText);

            if (command.CommandText.Contains("FROM \"AspNetUsers\"", StringComparison.Ordinal))
            {
                ActorIdBatches.Add(
                    command
                        .Parameters.Cast<DbParameter>()
                        .SelectMany(parameter =>
                            parameter.Value is Guid[] ids ? ids : Array.Empty<Guid>()
                        )
                        .ToArray()
                );
                OnActorRead?.Invoke(cancellationToken);
            }

            return ValueTask.FromResult(result);
        }
    }
}
