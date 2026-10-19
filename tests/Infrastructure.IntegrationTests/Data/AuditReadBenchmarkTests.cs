using System.Collections.Concurrent;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using BHMS_Backend.Application.Audit;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Infrastructure.Auditing;
using BHMS_Backend.Infrastructure.Data;
using BHMS_Backend.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace BHMS_Backend.Infrastructure.IntegrationTests.Data;

public partial class DatabaseConnectivityTests
{
    [TestCase(1_000_000)]
    [TestCase(10_000_000)]
    [Explicit(
        "Opt-in large-volume benchmark; creates and drops its own disposable Aspire database."
    )]
    public async Task AuditReadBenchmark(int records)
    {
        var database = "bhms_audit_benchmark_" + Guid.NewGuid().ToString("N");
        await using var admin = new NpgsqlConnection(_connectionString);
        await admin.OpenAsync();
        await using (var create = new NpgsqlCommand($"CREATE DATABASE \"{database}\"", admin))
        {
            await create.ExecuteNonQueryAsync();
        }

        try
        {
            var connection = new NpgsqlConnectionStringBuilder(_connectionString)
            {
                Database = database,
                CommandTimeout = 600,
            }.ConnectionString;
            await RunAuditBenchmarkAsync(connection, records);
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

    private static async Task RunAuditBenchmarkAsync(string connection, int records)
    {
        var capture = new BenchmarkSqlCapture();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseNpgsql(connection)
            .Options;
        await using var setup = new ApplicationDbContext(options);
        var migrations = setup.Database.GetMigrations().ToArray();
        var auditIndexPosition = Array.FindIndex(
            migrations,
            x => x.EndsWith("_AuditReadIndexes", StringComparison.Ordinal)
        );
        await setup.GetService<IMigrator>().MigrateAsync(migrations[auditIndexPosition - 1]);
        // Bulk generation is not a production write benchmark. Rebuild indexes after generation.
        var oldIndexes = await setup
            .Database.SqlQueryRaw<string>(
                """
                SELECT indexname AS "Value" FROM pg_indexes WHERE tablename = 'AuditEvents' AND indexname <> 'PK_AuditEvents'
                """
            )
            .ToListAsync();
        await using var seedConnection = new NpgsqlConnection(connection);
        await seedConnection.OpenAsync();

        foreach (var index in oldIndexes)
        {
            // PostgreSQL identifiers cannot be parameters. Quote catalog identifiers from this
            // freshly migrated disposable database; no caller-supplied names are accepted.
            await using var drop = new NpgsqlCommand(
                $"DROP INDEX \"{index.Replace("\"", "\"\"")}\"",
                seedConnection
            );
            await drop.ExecuteNonQueryAsync();
        }

        var now = DateTimeOffset.UtcNow;
        setup.Users.AddRange(
            Enumerable
                .Range(0, 2000)
                .Select(i => new ApplicationUser
                {
                    Id = StableId("actor:" + i),
                    DisplayName = $"Synthetic actor {i:D4}",
                    IsActive = i % 7 != 0,
                })
        );
        await setup.SaveChangesAsync();
        setup.ChangeTracker.Clear();
        var seedWatch = Stopwatch.StartNew();

        for (var start = 1; start <= records; start += 100_000)
        {
            var end = Math.Min(records, start + 99_999);
            await setup.Database.ExecuteSqlInterpolatedAsync(
                $$"""
                INSERT INTO "AuditEvents" ("Id", "OccurredAtUtc", "ActorKind", "ActorId", "ActorRolesJson", "ActorCapabilitiesJson", "Action", "RequiredCapability", "ResourceType", "ResourceId", "PropertyId", "Outcome", "ReasonCode", "ResourceReference", "ChangesJson", "WorkflowReference")
                SELECT md5('event:' || i)::uuid, {{now}} - ((i % 3650000) * interval '8.64 seconds'), 'User', md5('actor:' || (i % 2000))::uuid,
                    '[{"id":"00000000-0000-0000-0000-000000000001","name":"Synthetic operational role"}]'::jsonb,
                    '["property.read","property.manage","tenant.read","tenant.manage","tenant.sensitive.read","contract.read","contract.manage","deposit.record","billing.read","billing.manage","invoice.read","invoice.manage","payment.record","audit.read","report.operational.read","report.financial.read"]'::jsonb,
                    CASE WHEN i % 10 = 0 THEN 'building.update' ELSE 'property.update' END, 'property.manage',
                    CASE WHEN i % 10 = 0 THEN 'Building' ELSE 'Property' END, md5('resource:' || (i / 10))::uuid,
                    CASE WHEN i % 100 = 0 THEN NULL WHEN i % 10 < 7 THEN md5('property:0')::uuid ELSE md5('property:' || (i % 100 + 1))::uuid END,
                    CASE WHEN i % 997 = 0 THEN 'Denied' ELSE 'Succeeded' END,
                    CASE WHEN i % 997 = 0 THEN 'access.missing_capability' ELSE NULL END, 'SYNTHETIC-CODE',
                    '[{"name":"Name","before":"Synthetic prior operational name","after":"Synthetic revised operational name"},{"name":"Description","before":"[set]","after":"[set]"}]'::jsonb,
                    CASE WHEN i % 3 = 0 THEN 'workflow:' || (i / 8) ELSE NULL END
                FROM generate_series({{start}}, {{end}}) i
                """
            );
            TestContext.Progress.WriteLine(
                $"Audit benchmark: seeded {end:N0}/{records:N0} synthetic events."
            );
        }

        seedWatch.Stop();
        var migrationWatch = Stopwatch.StartNew();
        await setup.Database.MigrateAsync();
        migrationWatch.Stop();
        await setup.Database.ExecuteSqlRawAsync(
            "ANALYZE \"AuditEvents\"; ANALYZE \"AspNetUsers\";"
        );
        var hot = StableId("property:0");
        var actor = StableId("actor:1");
        var global = new PropertyScope(true, new HashSet<Guid>());
        var property = new PropertyScope(false, new HashSet<Guid> { hot });
        var recent = new AuditFilters(FromUtc: now.AddDays(-7), ToUtc: now, Limit: 50);
        // OFFSET is used only to locate a deep measurement position, not by the read adapter.
        var deep = await setup
            .AuditEvents.OrderByDescending(x => x.OccurredAtUtc)
            .ThenByDescending(x => x.Id)
            .Skip(records / 2)
            .Select(x => new { x.Id, x.OccurredAtUtc })
            .FirstAsync();
        var deepFilters = recent with { FromUtc = now.AddYears(-2) };
        var cursor = new AuditCursor(
            1,
            "events",
            actor,
            Guid.NewGuid(),
            deepFilters,
            deep.Id,
            deep.OccurredAtUtc
        );
        var patterns = new BenchmarkPattern[]
        {
            new("global-recent", global, recent),
            new("global-older", global, deepFilters),
            new("global-deep", global, deepFilters, cursor),
            new("property-recent", property, recent),
            new(
                "multi-property",
                new(
                    false,
                    new HashSet<Guid> { hot, StableId("property:8"), StableId("property:9") }
                ),
                recent
            ),
            new("actor", global, recent with { ActorId = actor }),
            new("property-actor", property, recent with { ActorId = actor }),
            new("property-action", property, recent with { Action = "building.update" }),
            new(
                "denied-reason",
                property,
                recent with
                {
                    Outcome = "Denied",
                    ReasonCode = "access.missing_capability",
                }
            ),
            new("global-denied", global, recent with { Outcome = "Denied" }),
            new(
                "resource",
                global,
                new(
                    ResourceType: "Property",
                    ResourceId: StableId("resource:" + (records / 20)),
                    ToUtc: now,
                    Limit: 50
                )
            ),
            new(
                "workflow",
                property,
                new(WorkflowReference: "workflow:" + (records / 16), ToUtc: now, Limit: 50)
            ),
            new("actors", property, recent with { Limit = 20 }, Actors: true),
            new(
                "detail",
                property,
                recent,
                DetailId: await setup
                    .AuditEvents.Where(x => x.PropertyId == hot)
                    .Select(x => x.Id)
                    .FirstAsync()
            ),
        };
        var results = new List<object>();
        var plans = new Dictionary<string, string>();
        // The extension is installed only in this disposable database. Evict only this
        // database's buffers; never flush the host OS cache or another database's pages.
        await setup.Database.ExecuteSqlRawAsync("CREATE EXTENSION pg_buffercache");
        var coldResults = new List<object>();

        foreach (var pattern in patterns)
        {
            var observations = new List<object>();

            for (var sample = 0; sample < 3; sample++)
            {
                var evicted = await setup
                    .Database.SqlQueryRaw<int>(
                        """
                        SELECT count(*) FILTER (WHERE pg_buffercache_evict(bufferid))::integer AS "Value"
                        FROM pg_buffercache
                        WHERE reldatabase = (SELECT oid FROM pg_database WHERE datname = current_database())
                        AND relfilenode IN (SELECT relfilenode FROM pg_class WHERE relname IN ('AuditEvents', 'AspNetUsers', 'PK_AuditEvents', 'PK_AspNetUsers') OR relname LIKE 'IX_AuditEvents_%')
                        """
                    )
                    .SingleAsync();
                var remaining = await setup
                    .Database.SqlQueryRaw<int>(
                        """
                        SELECT count(*)::integer AS "Value" FROM pg_buffercache
                        WHERE reldatabase = (SELECT oid FROM pg_database WHERE datname = current_database())
                        AND relfilenode IN (SELECT relfilenode FROM pg_class WHERE relname IN ('AuditEvents', 'AspNetUsers', 'PK_AuditEvents', 'PK_AspNetUsers') OR relname LIKE 'IX_AuditEvents_%')
                        """
                    )
                    .SingleAsync();
                await using var context = new ApplicationDbContext(options);
                var watch = Stopwatch.StartNew();
                var count = await ExecutePatternAsync(context, pattern);
                watch.Stop();
                observations.Add(
                    new
                    {
                        EvictedBuffers = evicted,
                        RemainingBuffersBeforeRead = remaining,
                        ElapsedMs = watch.Elapsed.TotalMilliseconds,
                        Returned = count,
                    }
                );
            }

            coldResults.Add(new { pattern.Name, Observations = observations });
        }

        var writeTimes = new ConcurrentBag<double>();

        for (var i = 0; i < 20; i++)
        {
            await BenchmarkWriteAsync(options, hot, actor, writeTimes);
        }

        var baselineWrites = Percentiles(writeTimes.ToArray());
        writeTimes.Clear();
        using var stopWriter = new CancellationTokenSource();
        var writer = Task.Run(async () =>
        {
            while (!stopWriter.IsCancellationRequested)
            {
                await BenchmarkWriteAsync(options, hot, actor, writeTimes);

                try
                {
                    await Task.Delay(100, stopWriter.Token);
                }
                catch (OperationCanceledException) when (stopWriter.IsCancellationRequested)
                {
                    break;
                }
            }
        });

        try
        {
            foreach (var pattern in patterns)
            {
                await using var probe = new ApplicationDbContext(
                    new DbContextOptionsBuilder<ApplicationDbContext>()
                        .UseNpgsql(connection)
                        .AddInterceptors(capture)
                        .Options
                );
                var firstWatch = Stopwatch.StartNew();
                var returned = await ExecutePatternAsync(probe, pattern);
                firstWatch.Stop();
                plans[pattern.Name] = await capture.ExplainAsync(connection);

                foreach (var concurrency in new[] { 1, 10, 25 })
                {
                    var latencies = new ConcurrentBag<double>();
                    await Task.WhenAll(
                        Enumerable
                            .Range(0, concurrency)
                            .Select(async _ =>
                            {
                                await using var context = new ApplicationDbContext(options);

                                for (var iteration = 0; iteration < 10; iteration++)
                                {
                                    var watch = Stopwatch.StartNew();
                                    await ExecutePatternAsync(context, pattern);
                                    watch.Stop();
                                    latencies.Add(watch.Elapsed.TotalMilliseconds);
                                }
                            })
                    );
                    results.Add(
                        new
                        {
                            pattern.Name,
                            Concurrency = concurrency,
                            FirstObservedMs = firstWatch.Elapsed.TotalMilliseconds,
                            Returned = returned,
                            Samples = latencies.Count,
                            LatencyMs = Percentiles(latencies.ToArray()),
                        }
                    );
                }

                TestContext.Progress.WriteLine(
                    $"Audit benchmark: measured {records:N0} / {pattern.Name}."
                );
            }
        }
        finally
        {
            stopWriter.Cancel();
            await writer;
        }

        var sizes = await setup
            .Database.SqlQueryRaw<string>(
                """
                SELECT json_build_object('tableBytes', pg_table_size('"AuditEvents"'), 'indexBytes', pg_indexes_size('"AuditEvents"'))::text AS "Value"
                """
            )
            .SingleAsync();
        var version = await setup
            .Database.SqlQueryRaw<string>("SELECT version() AS \"Value\"")
            .SingleAsync();
        var settings = await setup
            .Database.SqlQueryRaw<string>(
                """
                SELECT json_object_agg(name, setting)::text AS "Value" FROM pg_settings
                WHERE name IN ('shared_buffers', 'work_mem', 'effective_cache_size', 'max_connections')
                """
            )
            .SingleAsync();
        var output = Path.Combine(
            RepositoryRoot(),
            "artifacts",
            "audit-benchmark",
            records.ToString()
        );
        Directory.CreateDirectory(output);
        await File.WriteAllTextAsync(
            Path.Combine(output, "measurements.json"),
            JsonSerializer.Serialize(
                new
                {
                    Records = records,
                    GeneratedAtUtc = DateTimeOffset.UtcNow,
                    SeedSeconds = seedWatch.Elapsed.TotalSeconds,
                    IndexSeconds = migrationWatch.Elapsed.TotalSeconds,
                    DatabaseVersion = version,
                    DatabaseSettings = settings,
                    Runtime = System
                        .Runtime
                        .InteropServices
                        .RuntimeInformation
                        .FrameworkDescription,
                    HostOs = System.Runtime.InteropServices.RuntimeInformation.OSDescription,
                    HostProcessors = Environment.ProcessorCount,
                    CacheNote = "PostgreSQL-buffer cold reads use pg_buffercache eviction with remaining-buffer counts. OS/storage caches are uncontrolled. Concurrent series reuse warmed paths; the entire dataset cannot fit in shared_buffers.",
                    Sizes = JsonSerializer.Deserialize<JsonElement>(sizes),
                    BaselineWriteMs = baselineWrites,
                    ConcurrentWrites = writeTimes.Count,
                    ConcurrentWriteMs = Percentiles(writeTimes.ToArray()),
                    Results = results,
                    PostgreSqlBufferCold = coldResults,
                },
                new JsonSerializerOptions { WriteIndented = true }
            )
        );
        await File.WriteAllTextAsync(
            Path.Combine(output, "plans.json"),
            JsonSerializer.Serialize(plans, new JsonSerializerOptions { WriteIndented = true })
        );
        TestContext.Progress.WriteLine($"Audit benchmark evidence: {output}");
    }

    private static async Task<int> ExecutePatternAsync(
        ApplicationDbContext context,
        BenchmarkPattern pattern
    )
    {
        var store = new AuditReadStore(context, s_mapper);

        if (pattern.DetailId.HasValue)
        {
            return
                await store.ReadDetailAsync(
                    pattern.Scope,
                    pattern.DetailId.Value,
                    CancellationToken.None
                )
                    is null
                ? 0
                : 1;
        }

        return pattern.Actors
            ? (
                await store.ReadActorsAsync(
                    pattern.Scope,
                    pattern.Filters,
                    pattern.Cursor,
                    CancellationToken.None
                )
            ).Count
            : (
                await store.ReadEventsAsync(
                    pattern.Scope,
                    pattern.Filters,
                    pattern.Cursor,
                    CancellationToken.None
                )
            ).Count;
    }

    private static async Task BenchmarkWriteAsync(
        DbContextOptions<ApplicationDbContext> options,
        Guid property,
        Guid actor,
        ConcurrentBag<double> times
    )
    {
        await using var context = new ApplicationDbContext(options);
        var watch = Stopwatch.StartNew();
        await context.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO "AuditEvents" ("Id", "OccurredAtUtc", "ActorKind", "ActorId", "ActorRolesJson", "ActorCapabilitiesJson", "Action", "ResourceType", "ResourceId", "PropertyId", "Outcome", "ChangesJson")
            VALUES ({Guid.CreateVersion7()}, now(), 'User', {actor}, '[]', '[]', 'property.update', 'Property', {Guid.NewGuid()}, {property}, 'Succeeded', '[]')
            """
        );
        watch.Stop();
        times.Add(watch.Elapsed.TotalMilliseconds);
    }

    private static object Percentiles(double[] values)
    {
        Array.Sort(values);
        double P(double percentile) =>
            values.Length == 0
                ? 0
                : values[
                    Math.Clamp(
                        (int)Math.Ceiling(values.Length * percentile) - 1,
                        0,
                        values.Length - 1
                    )
                ];

        return new
        {
            P50 = P(.50),
            P95 = P(.95),
            P99 = P(.99),
        };
    }

    private static Guid StableId(string value) =>
        Guid.Parse(Convert.ToHexString(MD5.HashData(Encoding.UTF8.GetBytes(value))));

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (
            directory is not null
            && !File.Exists(Path.Combine(directory.FullName, "BHMS_Backend.slnx"))
        )
        {
            directory = directory.Parent;
        }

        return directory?.FullName
            ?? throw new InvalidOperationException(
                "Run the benchmark from the repository checkout."
            );
    }

    private sealed record BenchmarkPattern(
        string Name,
        PropertyScope Scope,
        AuditFilters Filters,
        AuditCursor? Cursor = null,
        bool Actors = false,
        Guid? DetailId = null
    );

    private sealed class BenchmarkSqlCapture
        : Microsoft.EntityFrameworkCore.Diagnostics.DbCommandInterceptor
    {
        private string _sql = string.Empty;

        private NpgsqlParameter[] _parameters = [];

        public override ValueTask<Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<System.Data.Common.DbDataReader>> ReaderExecutingAsync(
            System.Data.Common.DbCommand command,
            Microsoft.EntityFrameworkCore.Diagnostics.CommandEventData eventData,
            Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<System.Data.Common.DbDataReader> result,
            CancellationToken cancellationToken = default
        )
        {
            _sql = command.CommandText;
            _parameters = command
                .Parameters.Cast<NpgsqlParameter>()
                .Select(x => new NpgsqlParameter(x.ParameterName, x.NpgsqlDbType)
                {
                    Value = x.Value,
                })
                .ToArray();

            return ValueTask.FromResult(result);
        }

        public async Task<string> ExplainAsync(string connection)
        {
            await using var db = new NpgsqlConnection(connection);
            await db.OpenAsync();
            await using var command = new NpgsqlCommand(
                "EXPLAIN (ANALYZE, BUFFERS, FORMAT JSON) " + _sql,
                db
            );
            command.Parameters.AddRange(_parameters);

            return (string)(await command.ExecuteScalarAsync())!;
        }
    }
}
