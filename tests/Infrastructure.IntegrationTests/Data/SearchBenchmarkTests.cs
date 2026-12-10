using System.Diagnostics;
using System.Text.Json;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Reports.Common;
using BHMS_Backend.Application.Reports.Search;
using BHMS_Backend.Application.Reports.Search.Queries.Search;
using BHMS_Backend.Domain.Common;
using BHMS_Backend.Domain.Constants;

namespace BHMS_Backend.Infrastructure.IntegrationTests.Data;

public partial class DatabaseConnectivityTests
{
    // Two queries a kind (count, then a page), plus one lookup of the Tenants' Property codes.
    private static readonly int s_searchQueryBudget = (SearchKinds.All.Count * 2) + 1;

    [Test]
    public Task SearchShouldStayWithinItsQueryBudget() =>
        WithBenchmarkDatabaseAsync(async connection =>
        {
            await MigrateAndSeedAsync(
                connection,
                new ReportBenchmarkScale(
                    Properties: 3,
                    RoomsPerProperty: 10,
                    ContractsPerRoom: 2,
                    Tenants: 50
                )
            );
            var budget = new QueryBudget();
            await using var context = budget.CreateContext(connection);
            var access = new CurrentAccess();
            access.SetScope(new PropertyScope(true, new HashSet<Guid>()));
            var handler = new SearchQueryHandler(context, access, TimeProvider.System);

            budget.Reset();
            var matching = await handler.Handle(new SearchQuery("1"), CancellationToken.None);
            var matchingCommands = DataQueries(budget);
            budget.Reset();
            var missing = await handler.Handle(new SearchQuery("zzzz"), CancellationToken.None);
            var missingCommands = DataQueries(budget);

            matching.Value.Groups.Select(group => group.Kind).ShouldBe(SearchKinds.All);
            matching.Value.Groups.ShouldAllBe(group => group.TotalCount > 0);
            matchingCommands.ShouldBeLessThanOrEqualTo(s_searchQueryBudget);
            missing.Value.Groups.ShouldAllBe(group => group.TotalCount == 0);
            missingCommands.ShouldBe(
                SearchKinds.All.Count,
                "a search with no match sends only the counts"
            );
        });

    [Test]
    [Category("Benchmark")]
    [Explicit(
        "Opt-in search benchmark; seeds and drops its own disposable Aspire database. Run with --filter TestCategory=Benchmark."
    )]
    public Task SearchBenchmark() =>
        WithBenchmarkDatabaseAsync(connection =>
            RunSearchBenchmarkAsync(connection, new ReportBenchmarkScale())
        );

    private static async Task RunSearchBenchmarkAsync(string connection, ReportBenchmarkScale scale)
    {
        var seedWatch = await MigrateAndSeedAsync(connection, scale);
        var propertyIds = Enumerable
            .Range(1, scale.Properties)
            .Select(number => StableId("bench:property:" + number))
            .ToArray();
        var scopes = new (string Name, PropertyScope Access)[]
        {
            ("owner-all-properties", new PropertyScope(true, new HashSet<Guid>())),
            ("manager-ten-properties", Assigned(propertyIds.Take(10), Roles.Manager)),
            ("cashier-one-property", Assigned(propertyIds.Take(1), Roles.CashierAccountant)),
        };
        var terms = new (string Name, string Term)[]
        {
            ("room-code-exact", "R7"),
            ("contract-code-exact", "BC-777"),
            ("invoice-code-partial", "INV-1000-1"),
            ("tenant-name", "benchmark tenant 77"),
            ("tenant-phone", "0900000077"),
            ("document-number", "079000000077"),
            ("no-match", "zzzz"),
        };
        var budget = new QueryBudget();
        await using var context = budget.CreateContext(connection);
        var results = new List<object>();
        var plans = new Dictionary<string, object>();
        var today = BusinessCalendar.Today(DateTimeOffset.UtcNow);

        foreach (var (scopeName, access) in scopes)
        {
            var current = new CurrentAccess();
            current.SetScope(access);
            var handler = new SearchQueryHandler(context, current, TimeProvider.System);
            foreach (var (termName, term) in terms)
            {
                async Task<int> RunAsync()
                {
                    var result = await handler.Handle(
                        new SearchQuery(term),
                        CancellationToken.None
                    );
                    return result.Value.Groups.Sum(group => group.TotalCount);
                }

                budget.Reset();
                var matches = await RunAsync();
                var commands = DataQueries(budget);
                commands.ShouldBeLessThanOrEqualTo(s_searchQueryBudget);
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
                        Scope = scopeName,
                        Term = termName,
                        Matches = matches,
                        Commands = commands,
                        P50Ms = times[times.Count / 2],
                        P95Ms = times[(int)Math.Ceiling(times.Count * 0.95) - 1],
                    }
                );
            }
        }

        // Plans of each kind's count and page query, for the widest and the narrowest scope.
        foreach (
            var (scopeName, access) in scopes.Where(item => item.Name != "manager-ten-properties")
        )
        {
            var scope = ReportScope.Resolve(null, access);
            var sensitive = scopeName.StartsWith("cashier", StringComparison.Ordinal)
                ? ReportScope.Resolve(null, new PropertyScope(false, new HashSet<Guid>()))
                : scope;
            foreach (
                var (kind, term) in new[]
                {
                    (SearchKinds.Room, "R7"),
                    (SearchKinds.Contract, "BC-777"),
                    (SearchKinds.Invoice, "INV-1000-1"),
                    (SearchKinds.Debt, "INV-1000-1"),
                    (SearchKinds.Tenant, "benchmark tenant 77"),
                }
            )
            {
                var parsed = SearchTerm.Parse(term);
                foreach (var matching in new[] { false, true })
                {
                    var parsedTerm = matching ? parsed : SearchTerm.Parse("zzzz");
                    budget.Reset();
                    _ = kind switch
                    {
                        SearchKinds.Room => await SearchSources.RoomsAsync(
                            context,
                            scope,
                            parsedTerm,
                            10,
                            default
                        ),
                        SearchKinds.Contract => await SearchSources.ContractsAsync(
                            context,
                            scope,
                            parsedTerm,
                            10,
                            default
                        ),
                        SearchKinds.Invoice => await SearchSources.InvoicesAsync(
                            context,
                            scope,
                            parsedTerm,
                            10,
                            default
                        ),
                        SearchKinds.Debt => await SearchSources.DebtAsync(
                            context,
                            scope,
                            parsedTerm,
                            null,
                            today,
                            10,
                            default
                        ),
                        _ => await SearchSources.TenantsAsync(
                            context,
                            scope,
                            sensitive,
                            parsedTerm,
                            10,
                            default
                        ),
                    };
                    plans[$"{scopeName}/{kind}/{(matching ? "page" : "count")}"] = Summarize(
                        await budget.ExplainLastAsync(connection)
                    );
                }
            }
        }

        var output = Path.Combine(RepositoryRoot(), "artifacts", "report-benchmark");
        Directory.CreateDirectory(output);
        await File.WriteAllTextAsync(
            Path.Combine(output, "search.json"),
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
        TestContext.Progress.WriteLine($"Search benchmark evidence: {output}");
    }

    private static PropertyScope Assigned(IEnumerable<Guid> ids, string role)
    {
        var roles = ids.ToDictionary(id => id, _ => role);
        return new PropertyScope(false, roles.Keys.ToHashSet()) { Roles = roles };
    }

    // The scans, joins and the time of a plan, without its row-level detail.
    private static object Summarize(string plan)
    {
        using var json = JsonDocument.Parse(plan);
        var root = json.RootElement[0];
        var nodes = new List<string>();
        void Walk(JsonElement node)
        {
            var type = node.GetProperty("Node Type").GetString();
            var relation = node.TryGetProperty("Relation Name", out var name)
                ? name.GetString()
                : null;
            var index = node.TryGetProperty("Index Name", out var idx) ? idx.GetString() : null;
            nodes.Add(
                relation is null
                    ? type!
                    : $"{type} {relation}{(index is null ? "" : $" via {index}")}"
            );
            if (node.TryGetProperty("Plans", out var children))
            {
                foreach (var child in children.EnumerateArray())
                {
                    Walk(child);
                }
            }
        }
        Walk(root.GetProperty("Plan"));
        return new { ExecutionMs = root.GetProperty("Execution Time").GetDouble(), Nodes = nodes };
    }
}
