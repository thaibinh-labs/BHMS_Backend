using System.Diagnostics;
using System.Text.Json;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Payments.Queries;
using BHMS_Backend.Application.Payments.Queries.GetDebtTotals;
using BHMS_Backend.Application.Reports.Common;
using BHMS_Backend.Application.Reports.Financial;
using BHMS_Backend.Application.Reports.Financial.Queries.GetDebtBreakdown;
using BHMS_Backend.Application.Reports.Financial.Queries.GetFinancialSummary;
using BHMS_Backend.Application.Reports.Financial.Queries.GetRevenueSeries;
using BHMS_Backend.Application.Reports.Financial.Queries.SearchDeposits;
using BHMS_Backend.Application.Reports.Financial.Queries.SearchFinancialDebt;
using BHMS_Backend.Application.Reports.Financial.Queries.SearchRevenue;
using BHMS_Backend.Application.Reports.Operational;
using BHMS_Backend.Application.Reports.Operational.Queries.GetOperationalSummary;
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
    public Task ReportDebtTotalsBenchmark() =>
        WithBenchmarkDatabaseAsync(connection =>
            RunDebtTotalsBenchmarkAsync(connection, new ReportBenchmarkScale())
        );

    [Test]
    [Category("Benchmark")]
    [Explicit(
        "Opt-in report benchmark; seeds and drops its own disposable Aspire database. Run with --filter TestCategory=Benchmark."
    )]
    public Task ReportOperationalSummaryBenchmark() =>
        WithBenchmarkDatabaseAsync(connection =>
            RunOperationalSummaryBenchmarkAsync(connection, new ReportBenchmarkScale())
        );

    [Test]
    public Task OperationalSummaryShouldStayWithinItsQueryBudget() =>
        WithBenchmarkDatabaseAsync(connection =>
            RunOperationalSummaryBenchmarkAsync(
                connection,
                new ReportBenchmarkScale(
                    Properties: 3,
                    RoomsPerProperty: 10,
                    ContractsPerRoom: 2,
                    Tenants: 50
                ),
                samples: 0
            )
        );

    [Test]
    public Task FinancialReportsShouldStayWithinTheirQueryBudgets() =>
        WithBenchmarkDatabaseAsync(connection =>
            RunFinancialBenchmarkAsync(
                connection,
                new ReportBenchmarkScale(
                    Properties: 3,
                    RoomsPerProperty: 10,
                    ContractsPerRoom: 2,
                    Tenants: 50
                ),
                samples: 0
            )
        );

    [Test]
    [Category("Benchmark")]
    [Explicit(
        "Opt-in report benchmark; seeds and drops its own disposable Aspire database. Run with --filter TestCategory=Benchmark."
    )]
    public Task ReportFinancialBenchmark() =>
        WithBenchmarkDatabaseAsync(connection =>
            RunFinancialBenchmarkAsync(connection, new ReportBenchmarkScale())
        );

    private async Task WithBenchmarkDatabaseAsync(Func<string, Task> run)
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
            await run(
                new NpgsqlConnectionStringBuilder(_connectionString)
                {
                    Database = database,
                    CommandTimeout = 600,
                }.ConnectionString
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

    private static async Task RunDebtTotalsBenchmarkAsync(
        string connection,
        ReportBenchmarkScale scale
    )
    {
        var seedWatch = await MigrateAndSeedAsync(connection, scale);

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

    private static async Task<Stopwatch> MigrateAndSeedAsync(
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
        // The vacuum autovacuum would have run, so index-only scans can skip the heap.
        await using (var vacuum = new NpgsqlConnection(connection))
        {
            await vacuum.OpenAsync();
            await using var command = new NpgsqlCommand("VACUUM (ANALYZE)", vacuum)
            {
                CommandTimeout = 600,
            };
            await command.ExecuteNonQueryAsync();
        }
        seedWatch.Stop();
        return seedWatch;
    }

    private static async Task RunOperationalSummaryBenchmarkAsync(
        string connection,
        ReportBenchmarkScale scale,
        int samples = 20
    )
    {
        var seedWatch = await MigrateAndSeedAsync(connection, scale);
        var everything = new PropertyScope(true, new HashSet<Guid>());
        var propertyIds = Enumerable
            .Range(1, scale.Properties)
            .Select(number => StableId("bench:property:" + number))
            .ToArray();
        var selections = new (string Name, Guid[]? Ids)[]
        {
            ("all-properties", null),
            ("ten-properties", propertyIds.Take(10).ToArray()),
            ("one-property", propertyIds.Take(1).ToArray()),
        };
        var budget = new QueryBudget();
        await using var context = budget.CreateContext(connection);
        var access = new CurrentAccess();
        access.SetScope(everything);
        var handler = new GetOperationalSummaryQueryHandler(context, access, TimeProvider.System);
        var results = new List<object>();

        foreach (var (name, ids) in selections)
        {
            async Task<OperationalSummaryDto> RunAsync()
            {
                var result = await handler.Handle(
                    new GetOperationalSummaryQuery(ids),
                    CancellationToken.None
                );
                return result.Value;
            }

            budget.Reset();
            var summary = await RunAsync();
            var commands = DataQueries(budget);
            commands.ShouldBeLessThanOrEqualTo(4, $"{name} must stay within four SQL queries");
            await AssertOperationalSummaryAsync(connection, ids, summary);

            if (samples == 0)
            {
                continue;
            }

            for (var warm = 0; warm < 3; warm++)
            {
                await RunAsync();
            }

            var times = new List<double>();
            for (var sample = 0; sample < samples; sample++)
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
                    summary.Totals,
                    Queries = commands,
                    P50Ms = times[times.Count / 2],
                    P95Ms = times[(int)Math.Ceiling(times.Count * 0.95) - 1],
                }
            );
        }

        if (samples == 0)
        {
            return;
        }

        var output = Path.Combine(RepositoryRoot(), "artifacts", "report-benchmark");
        Directory.CreateDirectory(output);
        await File.WriteAllTextAsync(
            Path.Combine(output, "operational-summary.json"),
            JsonSerializer.Serialize(
                new
                {
                    GeneratedAtUtc = DateTimeOffset.UtcNow,
                    SeedSeconds = seedWatch.Elapsed.TotalSeconds,
                    Rows = await RowCountsAsync(connection),
                    Results = results,
                },
                new JsonSerializerOptions { WriteIndented = true }
            )
        );
        TestContext.Progress.WriteLine($"Report benchmark evidence: {output}");
    }

    private static async Task RunFinancialBenchmarkAsync(
        string connection,
        ReportBenchmarkScale scale,
        int samples = 20
    )
    {
        var seedWatch = await MigrateAndSeedAsync(connection, scale);
        var today = BusinessCalendar.Today(DateTimeOffset.UtcNow);
        var from = today.AddDays(-180);
        var everything = new PropertyScope(true, new HashSet<Guid>());
        var propertyIds = Enumerable
            .Range(1, scale.Properties)
            .Select(number => StableId("bench:property:" + number))
            .ToArray();
        var selections = new (string Name, Guid[]? Ids)[]
        {
            ("all-properties", null),
            ("ten-properties", propertyIds.Take(Math.Min(10, propertyIds.Length)).ToArray()),
            ("one-property", propertyIds.Take(1).ToArray()),
        };
        var budget = new QueryBudget();
        await using var context = budget.CreateContext(connection);
        var access = new CurrentAccess();
        access.SetScope(everything);
        var summary = new GetFinancialSummaryQueryHandler(context, access, TimeProvider.System);
        var series = new GetRevenueSeriesQueryHandler(context, access, TimeProvider.System);
        var breakdown = new GetDebtBreakdownQueryHandler(context, access, TimeProvider.System);
        var results = new List<object>();

        foreach (var (name, ids) in selections)
        {
            var endpoints = new (string Endpoint, int Limit, Func<Task> Run)[]
            {
                (
                    "summary",
                    5,
                    async () =>
                        (
                            await summary.Handle(
                                new(ids, from, today, true),
                                CancellationToken.None
                            )
                        ).IsSuccess.ShouldBeTrue()
                ),
                (
                    "revenue-series",
                    1,
                    async () =>
                        (
                            await series.Handle(new(ids, 6, today), CancellationToken.None)
                        ).IsSuccess.ShouldBeTrue()
                ),
                (
                    "debt-breakdown",
                    2,
                    async () =>
                        (
                            await breakdown.Handle(new(ids), CancellationToken.None)
                        ).IsSuccess.ShouldBeTrue()
                ),
            };
            foreach (var (endpoint, limit, run) in endpoints)
            {
                budget.Reset();
                await run();
                var queries = DataQueries(budget);
                queries.ShouldBeLessThanOrEqualTo(limit, $"{endpoint} {name} query budget");
                if (samples == 0)
                {
                    continue;
                }

                for (var warm = 0; warm < 3; warm++)
                {
                    await run();
                }

                var times = new List<double>();
                for (var sample = 0; sample < samples; sample++)
                {
                    var watch = Stopwatch.StartNew();
                    await run();
                    watch.Stop();
                    times.Add(watch.Elapsed.TotalMilliseconds);
                }
                times.Sort();
                results.Add(
                    new
                    {
                        Endpoint = endpoint,
                        Scope = name,
                        Queries = queries,
                        P50Ms = times[times.Count / 2],
                        P95Ms = times[(int)Math.Ceiling(times.Count * 0.95) - 1],
                    }
                );
            }
        }

        var all = (
            await summary.Handle(new(null, from, today, true), CancellationToken.None)
        ).Value;
        await AssertFinancialSummaryAsync(connection, from, today, all);
        await AssertDrilldownBudgetsAsync(connection, propertyIds.Take(1).ToArray(), from, today);
        if (samples == 0)
        {
            return;
        }

        var output = Path.Combine(RepositoryRoot(), "artifacts", "report-benchmark");
        Directory.CreateDirectory(output);
        await File.WriteAllTextAsync(
            Path.Combine(output, "financial-reports.json"),
            JsonSerializer.Serialize(
                new
                {
                    GeneratedAtUtc = DateTimeOffset.UtcNow,
                    SeedSeconds = seedWatch.Elapsed.TotalSeconds,
                    Rows = await RowCountsAsync(connection),
                    Totals = all.Totals,
                    Results = results,
                },
                new JsonSerializerOptions { WriteIndented = true }
            )
        );
        TestContext.Progress.WriteLine($"Report benchmark evidence: {output}");
    }

    // The same figures from plain SQL, so the benchmark also proves the summary at volume.
    private static async Task AssertFinancialSummaryAsync(
        string connection,
        DateOnly from,
        DateOnly to,
        FinancialSummaryDto summary
    )
    {
        await using var db = new NpgsqlConnection(connection);
        await db.OpenAsync();
        await using var command = new NpgsqlCommand(
            """
            WITH paid AS (SELECT "InvoiceId", sum("Amount") AS paid FROM "PaymentAllocations" GROUP BY "InvoiceId"),
                 debt AS (
                    SELECT i."DueDate", i."OriginalTotal" + i."AdjustmentTotal" - coalesce(p.paid, 0) AS outstanding
                    FROM "Invoices" i LEFT JOIN paid p ON p."InvoiceId" = i."Id"
                    WHERE i."Status" = 'issued' AND i."OriginalTotal" + i."AdjustmentTotal" > coalesce(p.paid, 0)),
                 alloc AS (SELECT "PaymentId", sum("Amount") AS total FROM "PaymentAllocations" GROUP BY "PaymentId"),
                 refunds AS (SELECT "PaymentId", sum("Amount") AS total FROM "PaymentRefunds" GROUP BY "PaymentId"),
                 open AS (
                    SELECT p."Amount" - coalesce(a.total, 0) - coalesce(r.total, 0) AS net
                    FROM "Payments" p LEFT JOIN alloc a ON a."PaymentId" = p."Id" LEFT JOIN refunds r ON r."PaymentId" = p."Id"
                    WHERE p."VoidedAt" IS NULL)
            SELECT
              (SELECT coalesce(sum("Amount"), 0) FROM "Payments" WHERE "VoidedAt" IS NULL AND "PaymentDate" BETWEEN @from AND @to),
              (SELECT coalesce(sum("Amount"), 0) FROM "PaymentRefunds" WHERE "RefundDate" BETWEEN @from AND @to),
              (SELECT coalesce(sum("OriginalTotal" + "AdjustmentTotal"), 0) FROM "Invoices" WHERE "Status" = 'issued' AND "IssueDate" BETWEEN @from AND @to),
              (SELECT coalesce(sum(outstanding), 0) FROM debt),
              (SELECT coalesce(sum(outstanding) FILTER (WHERE "DueDate" < @today), 0) FROM debt),
              (SELECT count(*) FROM debt),
              (SELECT count(*) FROM "ContractDeposits" WHERE "Status" = 'held'),
              (SELECT coalesce(sum("Amount"), 0) FROM "ContractDeposits" WHERE "Status" = 'held'),
              (SELECT count(*) FROM open WHERE net > 0),
              (SELECT coalesce(sum(net), 0) FROM open WHERE net > 0)
            """,
            db
        );
        command.Parameters.AddWithValue("from", from);
        command.Parameters.AddWithValue("to", to);
        command.Parameters.AddWithValue("today", BusinessCalendar.Today(summary.GeneratedAt));
        await using var reader = await command.ExecuteReaderAsync();
        await reader.ReadAsync();
        var totals = summary.Totals;
        totals.Revenue.Gross.ShouldBe((long)reader.GetDecimal(0));
        totals.Revenue.Refunded.ShouldBe((long)reader.GetDecimal(1));
        totals.Invoiced.ShouldBe((long)reader.GetDecimal(2));
        totals.Debt.Outstanding.ShouldBe((long)reader.GetDecimal(3));
        totals.Debt.Overdue.ShouldBe((long)reader.GetDecimal(4));
        totals.Debt.InvoiceCount.ShouldBe((int)reader.GetInt64(5));
        totals.Deposits.HeldCount.ShouldBe((int)reader.GetInt64(6));
        totals.Deposits.HeldTotal.ShouldBe((long)reader.GetDecimal(7));
        totals.Unallocated.PaymentCount.ShouldBe((int)reader.GetInt64(8));
        totals.Unallocated.Amount.ShouldBe((long)reader.GetDecimal(9));
        summary
            .Properties.Sum(property => property.Figures.Revenue.Gross)
            .ShouldBe(totals.Revenue.Gross);
        summary
            .Properties.Sum(property => property.Figures.Debt.Outstanding)
            .ShouldBe(totals.Debt.Outstanding);
    }

    // The read-only statement that opens the snapshot is setup, not a report query.
    /// <summary>A drilldown page is its rows and the Properties it reads, plus one count when the page is full.</summary>
    private static async Task AssertDrilldownBudgetsAsync(
        string connection,
        Guid[] propertyIds,
        DateOnly from,
        DateOnly to
    )
    {
        var budget = new QueryBudget();
        await using var context = budget.CreateContext(connection);
        var access = new CurrentAccess();
        access.SetScope(new PropertyScope(false, propertyIds.ToHashSet()));
        var revenue = new SearchRevenueQueryHandler(context, access, TimeProvider.System);
        var debt = new SearchFinancialDebtQueryHandler(context, access, TimeProvider.System);
        var deposits = new SearchDepositsQueryHandler(context, access, TimeProvider.System);
        var runs = new (string Name, Func<Task<bool>> Run)[]
        {
            (
                "revenue",
                async () =>
                    (
                        await revenue.Handle(
                            new(from, to) { PageSize = 100 },
                            CancellationToken.None
                        )
                    ).IsSuccess
            ),
            (
                "unallocated",
                async () =>
                    (
                        await revenue.Handle(
                            new(Kind: RevenueKinds.Unallocated) { PageSize = 100 },
                            CancellationToken.None
                        )
                    ).IsSuccess
            ),
            (
                "debt",
                async () =>
                    (
                        await debt.Handle(
                            new(Bucket: DebtBucketNames.Days8To30) { PageSize = 100 },
                            CancellationToken.None
                        )
                    ).IsSuccess
            ),
            (
                "deposits",
                async () =>
                    (
                        await deposits.Handle(new() { PageSize = 100 }, CancellationToken.None)
                    ).IsSuccess
            ),
        };
        foreach (var (name, run) in runs)
        {
            budget.Reset();
            (await run()).ShouldBeTrue(name);
            DataQueries(budget).ShouldBeLessThanOrEqualTo(2, $"{name} drilldown query budget");
        }
    }

    private static int DataQueries(QueryBudget budget) =>
        budget.Sql.Count(sql => sql != "SET TRANSACTION READ ONLY");

    // The same figures from plain SQL, so the benchmark also proves the summary at volume.
    private static async Task AssertOperationalSummaryAsync(
        string connection,
        Guid[]? propertyIds,
        OperationalSummaryDto summary
    )
    {
        await using var db = new NpgsqlConnection(connection);
        await db.OpenAsync();
        await using var command = new NpgsqlCommand(
            """
            SELECT
              (SELECT count(*) FROM "Rooms" r WHERE @ids IS NULL OR r."PropertyId" = ANY(@ids)),
              (SELECT count(*) FROM "Rooms" r WHERE r."Status" = 'occupied' AND (@ids IS NULL OR r."PropertyId" = ANY(@ids))),
              (SELECT count(*) FROM "Contracts" c WHERE c."Status" = 'active' AND (@ids IS NULL OR c."PropertyId" = ANY(@ids))),
              (SELECT count(*) FROM "Contracts" c WHERE c."Status" = 'active' AND c."PlannedEndDate" BETWEEN @today AND @last
                  AND (@ids IS NULL OR c."PropertyId" = ANY(@ids))),
              (SELECT count(*) FROM "Occupancies" o JOIN "Contracts" c ON c."Id" = o."ContractId"
                  WHERE o."Status" = 'active' AND (@ids IS NULL OR c."PropertyId" = ANY(@ids)))
            """,
            db
        );
        var today = BusinessCalendar.Today(summary.GeneratedAt);
        command.Parameters.AddWithValue(
            "ids",
            NpgsqlTypes.NpgsqlDbType.Array | NpgsqlTypes.NpgsqlDbType.Uuid,
            (object?)propertyIds ?? DBNull.Value
        );
        command.Parameters.AddWithValue("today", today);
        command.Parameters.AddWithValue("last", OperationalRules.LastEndingSoonDate(today));
        await using var reader = await command.ExecuteReaderAsync();
        await reader.ReadAsync();
        var totals = summary.Totals;
        totals.TotalRooms.ShouldBe((int)reader.GetInt64(0));
        totals.OccupiedRooms.ShouldBe((int)reader.GetInt64(1));
        totals.ActiveContracts.ShouldBe((int)reader.GetInt64(2));
        totals.ContractsEndingSoon.ShouldBe((int)reader.GetInt64(3));
        totals.CurrentOccupants.ShouldBe((int)reader.GetInt64(4));
        summary.Properties.Sum(property => property.Figures.TotalRooms).ShouldBe(totals.TotalRooms);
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
