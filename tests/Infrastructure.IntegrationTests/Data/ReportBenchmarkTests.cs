using System.Diagnostics;
using System.Text.Json;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Payments.Queries;
using BHMS_Backend.Application.Payments.Queries.GetDebtTotals;
using BHMS_Backend.Application.Reports.Common;
using BHMS_Backend.Domain.Common;
using BHMS_Backend.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace BHMS_Backend.Infrastructure.IntegrationTests.Data;

public partial class DatabaseConnectivityTests
{
    [Test]
    [Category("Benchmark")]
    [Explicit(
        "Opt-in report benchmark; seeds and drops its own disposable Aspire database. Run with --filter TestCategory=Benchmark."
    )]
    public async Task ReportDebtTotalsBenchmark()
    {
        var database = "bhms_report_benchmark_" + Guid.NewGuid().ToString("N");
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
            await RunDebtTotalsBenchmarkAsync(connection, new ReportBenchmarkScale());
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

    private static async Task RunDebtTotalsBenchmarkAsync(
        string connection,
        ReportBenchmarkScale scale
    )
    {
        await using (
            var migrator = new ApplicationDbContext(
                new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(connection).Options
            )
        )
        {
            await migrator.Database.MigrateAsync();
        }

        var seedWatch = Stopwatch.StartNew();
        await ReportBenchmarkSeed.SeedAsync(connection, scale);
        seedWatch.Stop();

        var today = BusinessCalendar.Today(DateTimeOffset.UtcNow);
        var everything = new PropertyScope(true, new HashSet<Guid>());
        var propertyIds = Enumerable
            .Range(1, scale.Properties)
            .Select(number => StableId("bench:property:" + number))
            .ToArray();
        var scopes = new[]
        {
            ("all-properties", ReportScope.Resolve(null, everything)),
            ("ten-properties", ReportScope.Resolve(propertyIds.Take(10), everything)),
            ("one-property", ReportScope.Resolve(propertyIds.Take(1), everything)),
        };

        var expected = await ExpectedDebtTotalsAsync(connection, today);
        var budget = new QueryBudget();
        await using var context = budget.CreateContext(connection);
        var results = new List<object>();
        var plans = new Dictionary<string, string>();

        foreach (var (name, scope) in scopes)
        {
            async Task<Application.Payments.DebtTotalsDto> RunAsync() =>
                await DebtTotals.OfAsync(
                    DebtFilter.Open(context, scope, new GetDebtTotalsQuery(Guid.Empty), today),
                    today,
                    CancellationToken.None
                );

            budget.Reset();
            var totals = await RunAsync();
            var commands = budget.Commands;
            commands.ShouldBe(1, $"{name} must be one SQL command");
            plans[name] = await budget.ExplainLastAsync(connection);
            if (name == "all-properties")
            {
                totals.ShouldBe(expected);
            }

            for (var warm = 0; warm < 3; warm++)
            {
                await RunAsync();
            }

            var times = new List<double>();
            for (var sample = 0; sample < 20; sample++)
            {
                var watch = Stopwatch.StartNew();
                await RunAsync();
                watch.Stop();
                times.Add(watch.Elapsed.TotalMilliseconds);
            }
            times.Sort();
            results.Add(
                new
                {
                    Scope = name,
                    totals.InvoiceCount,
                    totals.Outstanding,
                    totals.Overdue,
                    Commands = commands,
                    P50Ms = times[times.Count / 2],
                    P95Ms = times[(int)Math.Ceiling(times.Count * 0.95) - 1],
                }
            );
        }

        var output = Path.Combine(RepositoryRoot(), "artifacts", "report-benchmark");
        Directory.CreateDirectory(output);
        var json = new JsonSerializerOptions { WriteIndented = true };
        await File.WriteAllTextAsync(
            Path.Combine(output, "debt-totals.json"),
            JsonSerializer.Serialize(
                new
                {
                    GeneratedAtUtc = DateTimeOffset.UtcNow,
                    SeedSeconds = seedWatch.Elapsed.TotalSeconds,
                    Rows = await RowCountsAsync(connection),
                    Results = results,
                },
                json
            )
        );
        await File.WriteAllTextAsync(
            Path.Combine(output, "debt-totals-plans.json"),
            JsonSerializer.Serialize(plans, json)
        );
        TestContext.Progress.WriteLine($"Report benchmark evidence: {output}");
    }

    // The same figures from plain SQL, so the benchmark also proves the aggregate at volume.
    private static async Task<Application.Payments.DebtTotalsDto> ExpectedDebtTotalsAsync(
        string connection,
        DateOnly today
    )
    {
        await using var db = new NpgsqlConnection(connection);
        await db.OpenAsync();
        await using var command = new NpgsqlCommand(
            """
            SELECT count(*), coalesce(sum(i."OriginalTotal" + i."AdjustmentTotal" - coalesce(a.paid, 0)), 0),
                   coalesce(sum(CASE WHEN i."DueDate" < @today THEN i."OriginalTotal" + i."AdjustmentTotal" - coalesce(a.paid, 0) ELSE 0 END), 0)
            FROM "Invoices" i
            LEFT JOIN (SELECT "InvoiceId", sum("Amount") AS paid FROM "PaymentAllocations" GROUP BY "InvoiceId") a ON a."InvoiceId" = i."Id"
            WHERE i."Status" = 'issued' AND i."OriginalTotal" + i."AdjustmentTotal" > coalesce(a.paid, 0)
            """,
            db
        );
        command.Parameters.AddWithValue("today", today);
        await using var reader = await command.ExecuteReaderAsync();
        await reader.ReadAsync();
        return new((int)reader.GetInt64(0), (long)reader.GetDecimal(1), (long)reader.GetDecimal(2));
    }

    private static async Task<Dictionary<string, long>> RowCountsAsync(string connection)
    {
        var counts = new Dictionary<string, long>();
        await using var db = new NpgsqlConnection(connection);
        await db.OpenAsync();
        foreach (
            var table in new[]
            {
                "Properties",
                "Rooms",
                "Contracts",
                "Occupancies",
                "Invoices",
                "Payments",
                "PaymentAllocations",
            }
        )
        {
            await using var command = new NpgsqlCommand($"SELECT count(*) FROM \"{table}\"", db);
            counts[table] = (long)(await command.ExecuteScalarAsync())!;
        }
        return counts;
    }
}
