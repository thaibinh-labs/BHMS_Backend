using System.Diagnostics;
using System.Text.Json;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Reports.Financial.Queries.GetDebtBreakdown;
using BHMS_Backend.Application.Reports.Financial.Queries.GetFinancialSummary;
using BHMS_Backend.Application.Reports.Financial.Queries.GetRevenueSeries;
using BHMS_Backend.Application.Reports.Financial.Queries.SearchDeposits;
using BHMS_Backend.Application.Reports.Financial.Queries.SearchFinancialDebt;
using BHMS_Backend.Application.Reports.Financial.Queries.SearchRevenue;
using BHMS_Backend.Application.Reports.Operational.Queries.GetOperationalSummary;
using BHMS_Backend.Application.Reports.Operational.Queries.SearchOperationalContracts;
using BHMS_Backend.Application.Reports.Operational.Queries.SearchOperationalOccupants;
using BHMS_Backend.Application.Reports.Operational.Queries.SearchOperationalRooms;
using BHMS_Backend.Domain.Common;

namespace BHMS_Backend.Infrastructure.IntegrationTests.Data;

public partial class DatabaseConnectivityTests
{
    /// <summary>
    /// Times every report endpoint at 1, 10 and all Properties on the benchmark seed and keeps the
    /// execution plan of each of its queries. The label (BHMS_GATE_LABEL) names the output, so a run
    /// before and after an index change can be compared.
    /// </summary>
    [Test]
    [Category("Benchmark")]
    [Explicit(
        "Opt-in report gate; seeds and drops its own disposable Aspire database. Run with --filter TestCategory=Benchmark."
    )]
    public Task ReportGateBenchmark() =>
        WithBenchmarkDatabaseAsync(connection =>
            RunGateAsync(connection, new ReportBenchmarkScale())
        );

    private static async Task RunGateAsync(string connection, ReportBenchmarkScale scale)
    {
        var label = Environment.GetEnvironmentVariable("BHMS_GATE_LABEL") ?? "run";
        var seedWatch = await MigrateAndSeedAsync(connection, scale);
        var today = BusinessCalendar.Today(DateTimeOffset.UtcNow);
        var from = today.AddDays(-180);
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
        access.SetScope(new PropertyScope(true, new HashSet<Guid>()));
        var time = TimeProvider.System;
        var operational = new GetOperationalSummaryQueryHandler(context, access, time);
        var rooms = new SearchOperationalRoomsQueryHandler(context, access, time);
        var contracts = new SearchOperationalContractsQueryHandler(context, access, time);
        var occupants = new SearchOperationalOccupantsQueryHandler(context, access, time);
        var summary = new GetFinancialSummaryQueryHandler(context, access, time);
        var series = new GetRevenueSeriesQueryHandler(context, access, time);
        var breakdown = new GetDebtBreakdownQueryHandler(context, access, time);
        var revenue = new SearchRevenueQueryHandler(context, access, time);
        var debt = new SearchFinancialDebtQueryHandler(context, access, time);
        var deposits = new SearchDepositsQueryHandler(context, access, time);
        var results = new List<object>();
        var plans = new Dictionary<string, object>();
        var rawPlans = new Dictionary<string, IReadOnlyList<string>>();

        foreach (var (scopeName, ids) in selections)
        {
            var endpoints = new (string Name, int Target, Func<Task<bool>> Run)[]
            {
                (
                    "operational-summary",
                    100,
                    async () =>
                        (await operational.Handle(new(ids), CancellationToken.None)).IsSuccess
                ),
                (
                    "operational-rooms",
                    150,
                    async () =>
                        (
                            await rooms.Handle(
                                new() { PropertyIds = ids, PageSize = 100 },
                                CancellationToken.None
                            )
                        ).IsSuccess
                ),
                (
                    "operational-contracts",
                    150,
                    async () =>
                        (
                            await contracts.Handle(
                                new() { PropertyIds = ids, PageSize = 100 },
                                CancellationToken.None
                            )
                        ).IsSuccess
                ),
                (
                    "operational-occupants",
                    150,
                    async () =>
                        (
                            await occupants.Handle(
                                new() { PropertyIds = ids, PageSize = 100 },
                                CancellationToken.None
                            )
                        ).IsSuccess
                ),
                (
                    "financial-summary",
                    150,
                    async () =>
                        (
                            await summary.Handle(
                                new(ids, from, today, true),
                                CancellationToken.None
                            )
                        ).IsSuccess
                ),
                (
                    "revenue-series",
                    100,
                    async () =>
                        (await series.Handle(new(ids, 6, today), CancellationToken.None)).IsSuccess
                ),
                (
                    "debt-breakdown",
                    150,
                    async () => (await breakdown.Handle(new(ids), CancellationToken.None)).IsSuccess
                ),
                (
                    "revenue-drilldown",
                    150,
                    async () =>
                        (
                            await revenue.Handle(
                                new(from, today) { PropertyIds = ids, PageSize = 100 },
                                CancellationToken.None
                            )
                        ).IsSuccess
                ),
                (
                    "unallocated-drilldown",
                    150,
                    async () =>
                        (
                            await revenue.Handle(
                                new(Kind: "unallocated") { PropertyIds = ids, PageSize = 100 },
                                CancellationToken.None
                            )
                        ).IsSuccess
                ),
                (
                    "debt-drilldown",
                    150,
                    async () =>
                        (
                            await debt.Handle(
                                new() { PropertyIds = ids, PageSize = 100 },
                                CancellationToken.None
                            )
                        ).IsSuccess
                ),
                (
                    "deposit-drilldown",
                    150,
                    async () =>
                        (
                            await deposits.Handle(
                                new() { PropertyIds = ids, PageSize = 100 },
                                CancellationToken.None
                            )
                        ).IsSuccess
                ),
            };
            foreach (var (name, target, run) in endpoints)
            {
                budget.Reset();
                (await run()).ShouldBeTrue(name);
                var queries = DataQueries(budget);
                if (scopeName == "all-properties")
                {
                    var explained = await budget.ExplainAllAsync(connection);
                    rawPlans[name] = explained;
                    plans[name] = explained.Select(Summarize).ToList();
                }
                for (var warm = 0; warm < 3; warm++)
                {
                    await run();
                }
                var times = new List<double>();
                for (var sample = 0; sample < 20; sample++)
                {
                    var watch = Stopwatch.StartNew();
                    await run();
                    watch.Stop();
                    times.Add(watch.Elapsed.TotalMilliseconds);
                }
                times.Sort();
                var p95 = times[(int)Math.Ceiling(times.Count * 0.95) - 1];
                results.Add(
                    new
                    {
                        Endpoint = name,
                        Scope = scopeName,
                        Queries = queries,
                        TargetMs = target,
                        P50Ms = times[times.Count / 2],
                        P95Ms = p95,
                        Met = p95 <= target,
                    }
                );
            }
        }

        var output = Path.Combine(RepositoryRoot(), "artifacts", "report-benchmark");
        Directory.CreateDirectory(output);
        await File.WriteAllTextAsync(
            Path.Combine(output, $"gate-{label}.json"),
            JsonSerializer.Serialize(
                new
                {
                    GeneratedAtUtc = DateTimeOffset.UtcNow,
                    SeedSeconds = seedWatch.Elapsed.TotalSeconds,
                    Rows = await RowCountsAsync(connection),
                    Results = results,
                    Plans = plans,
                },
                new JsonSerializerOptions { WriteIndented = true }
            )
        );
        await File.WriteAllTextAsync(
            Path.Combine(output, $"gate-{label}-plans.json"),
            JsonSerializer.Serialize(rawPlans, new JsonSerializerOptions { WriteIndented = true })
        );
        TestContext.Progress.WriteLine($"Report gate evidence: {output}");
    }
}
