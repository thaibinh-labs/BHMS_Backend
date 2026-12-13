using System.Net;
using System.Text.Json;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.FunctionalTests.Properties;
using BHMS_Backend.Application.Reports.Financial.Queries.SearchFinancialDebt;
using BHMS_Backend.Domain.Common;
using BHMS_Backend.Domain.Contracts;
using BHMS_Backend.Domain.Invoices;
using BHMS_Backend.Domain.Payments;
using BHMS_Backend.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static BHMS_Backend.Application.FunctionalTests.Billing.BillingTestSupport;
using static BHMS_Backend.Application.FunctionalTests.Contracts.ContractFlow;
using Flow = BHMS_Backend.Application.FunctionalTests.Contracts.ContractFlow;

namespace BHMS_Backend.Application.FunctionalTests.Reports;

public sealed class FinancialReportTests : TestBase
{
    private const string Summary = "/api/v1/reports/financial/summary";
    private const string Series = "/api/v1/reports/financial/revenue-series";
    private const string Breakdown = "/api/v1/reports/financial/debt-breakdown";

    // Fixed past months, so the dates stay valid whenever the test runs.
    private static readonly DateOnly s_from = new(2026, 9, 1);
    private static readonly DateOnly s_to = new(2026, 9, 30);

    private static int s_sequence = 9000;

    private static async Task<JsonDocument> PostAsync(string token, string route, object? body)
    {
        using var response = await HierarchyTestSupport.SendAsync(
            token,
            HttpMethod.Post,
            route,
            body ?? new { }
        );
        return await Flow.ReadAsync(response, HttpStatusCode.OK);
    }

    private static object Period(bool compare = false, Guid[]? propertyIds = null) =>
        new
        {
            propertyIds,
            from = s_from,
            to = s_to,
            compare,
        };

    private static async Task<Payment> AddPaymentAsync(
        Setup setup,
        long amount,
        DateOnly date,
        PaymentMethod method = PaymentMethod.Cash,
        Action<Payment>? change = null
    )
    {
        var payment = Payment.Record(
            setup.Property.Id,
            null,
            setup.Property.Code.Value,
            Interlocked.Increment(ref s_sequence),
            amount,
            date,
            Today,
            method,
            method == PaymentMethod.BankTransfer ? "FT-REPORT" : null,
            null,
            null,
            DateTimeOffset.UtcNow
        );
        change?.Invoke(payment);
        await TestApp.AddAsync(payment);
        return payment;
    }

    private static void Refund(Payment payment, long amount, DateOnly date) =>
        payment.Refund(
            amount,
            date,
            Today,
            PaymentMethod.Cash,
            null,
            "Khách đổi ý",
            null,
            DateTimeOffset.UtcNow
        );

    /// <summary>An issued Invoice on its own Room, patched to the amount and dates a case needs.</summary>
    private static async Task<Issued> InvoiceAsync(
        Setup setup,
        string roomCode,
        long total,
        DateOnly due,
        DateOnly? issued = null,
        InvoiceStatus? status = null
    )
    {
        var room =
            roomCode == "R101" ? setup.RoomId : await AddRoomAsync(setup.Property.Id, roomCode);
        var invoice = await IssuedAsync(setup, room, $"Chủ {roomCode}", $"Bạn {roomCode}");
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await db
            .Invoices.Where(row => row.Id == invoice.InvoiceId)
            .ExecuteUpdateAsync(set =>
                set.SetProperty(row => row.OriginalTotal, (long?)total)
                    .SetProperty(row => row.AdjustmentTotal, 0L)
                    .SetProperty(row => row.DueDate, due)
                    .SetProperty(row => row.IssueDate, issued ?? Today)
                    .SetProperty(row => row.Status, status ?? InvoiceStatus.Issued)
            );
        return invoice;
    }

    private static async Task MoveInvoiceToRoomAsync(Guid invoiceId, Guid roomId, string roomCode)
    {
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await db
            .Invoices.Where(row => row.Id == invoiceId)
            .ExecuteUpdateAsync(set =>
                set.SetProperty(row => row.RoomId, roomId)
                    .SetProperty(row => row.RoomCode, roomCode)
            );
    }

    private static long Long(JsonElement element, params string[] path) =>
        path.Aggregate(element, (current, name) => current.GetProperty(name)).GetInt64();

    private static JsonElement Totals(JsonDocument json) => json.RootElement.GetProperty("totals");

    private static void ShouldReconcile(JsonDocument summary)
    {
        var totals = Totals(summary);
        var properties = summary.RootElement.GetProperty("properties").EnumerateArray().ToList();
        foreach (
            var path in new[]
            {
                new[] { "revenue", "gross" },
                ["revenue", "refunded"],
                ["revenue", "net"],
                ["invoiced"],
                ["debt", "outstanding"],
                ["debt", "overdue"],
                ["debt", "invoiceCount"],
                ["deposits", "heldTotal"],
                ["unallocated", "amount"],
            }
        )
        {
            Long(totals, path)
                .ShouldBe(
                    properties.Sum(p => Long(p.GetProperty("figures"), path)),
                    string.Join('.', path)
                );
        }
        var methods = summary.RootElement.GetProperty("methods").EnumerateArray().ToList();
        methods
            .Sum(m => Long(m.GetProperty("revenue"), "gross"))
            .ShouldBe(Long(totals, "revenue", "gross"));
        methods
            .Sum(m => Long(m.GetProperty("revenue"), "net"))
            .ShouldBe(Long(totals, "revenue", "net"));
    }

    [Test]
    public async Task RevenueShouldBeCollectedLessRefundedWithVoidedPaymentsAndInvoicesLeftOut()
    {
        var setup = await ArrangeAsync("FIN-REV");
        await AddPaymentAsync(
            setup,
            1_000_000,
            new(2026, 9, 5),
            change: payment => Refund(payment, 200_000, new(2026, 9, 6))
        );
        await AddPaymentAsync(
            setup,
            500_000,
            new(2026, 9, 7),
            PaymentMethod.BankTransfer,
            payment => payment.Void("Nhập nhầm", null, DateTimeOffset.UtcNow, out _)
        );
        await InvoiceAsync(setup, "R101", 9_000_000, Today.AddDays(5), new(2026, 8, 30));
        var owner = await HierarchyTestSupport.TokenAsync(setup.Owner);

        using var json = await PostAsync(owner, Summary, Period());

        Long(Totals(json), "revenue", "gross").ShouldBe(1_000_000);
        Long(Totals(json), "revenue", "refunded").ShouldBe(200_000);
        Long(Totals(json), "revenue", "net").ShouldBe(800_000);
        Long(Totals(json), "invoiced").ShouldBe(0);
        json.RootElement.GetProperty("comparison").ValueKind.ShouldBe(JsonValueKind.Null);
        var cash = json.RootElement.GetProperty("methods").EnumerateArray().First();
        cash.GetProperty("method").GetString().ShouldBe("cash");
        Long(cash.GetProperty("revenue"), "net").ShouldBe(800_000);
        ShouldReconcile(json);
    }

    [Test]
    public async Task MonthlyRevenueInvoicedAndThePreviousPeriodShouldFollowTheSpecNumbers()
    {
        var setup = await ArrangeAsync("FIN-CMP");
        await AddPaymentAsync(setup, 800_000, new(2026, 8, 10));
        await AddPaymentAsync(
            setup,
            1_200_000,
            new(2026, 9, 5),
            change: payment => Refund(payment, 200_000, new(2026, 9, 20))
        );
        await AddPaymentAsync(
            setup,
            300_000,
            new(2026, 9, 6),
            change: payment => payment.Void("Nhập nhầm", null, DateTimeOffset.UtcNow, out _)
        );
        await InvoiceAsync(setup, "R101", 1_500_000, Today.AddDays(5), new(2026, 9, 12));
        await InvoiceAsync(
            setup,
            "R102",
            400_000,
            Today.AddDays(5),
            new(2026, 9, 12),
            InvoiceStatus.Cancelled
        );
        var owner = await HierarchyTestSupport.TokenAsync(setup.Owner);

        using var summary = await PostAsync(owner, Summary, Period(compare: true));
        using var series = await PostAsync(owner, Series, new { months = 2, to = s_to });

        Long(Totals(summary), "revenue", "gross").ShouldBe(1_200_000);
        Long(Totals(summary), "revenue", "refunded").ShouldBe(200_000);
        Long(Totals(summary), "revenue", "net").ShouldBe(1_000_000);
        Long(Totals(summary), "invoiced").ShouldBe(1_500_000);
        var previous = summary.RootElement.GetProperty("previousPeriod");
        previous.GetProperty("from").GetString().ShouldBe("2026-08-02");
        previous.GetProperty("to").GetString().ShouldBe("2026-08-31");
        var net = summary.RootElement.GetProperty("comparison").GetProperty("net");
        net.GetProperty("previous").GetInt64().ShouldBe(800_000);
        net.GetProperty("delta").GetInt64().ShouldBe(200_000);
        net.GetProperty("percent").GetDecimal().ShouldBe(25m);
        summary
            .RootElement.GetProperty("comparison")
            .GetProperty("invoiced")
            .GetProperty("percent")
            .ValueKind.ShouldBe(JsonValueKind.Null);
        var months = series.RootElement.GetProperty("months").EnumerateArray().ToList();
        months.Select(m => m.GetProperty("month").GetString()).ShouldBe(["2026-08", "2026-09"]);
        Long(months[0].GetProperty("revenue"), "net").ShouldBe(800_000);
        Long(months[1].GetProperty("revenue"), "gross").ShouldBe(1_200_000);
        Long(months[1].GetProperty("revenue"), "net").ShouldBe(1_000_000);
        months[1].GetProperty("invoiced").GetInt64().ShouldBe(1_500_000);
        ShouldReconcile(summary);
    }

    [Test]
    public async Task SeriesShouldFillMonthsWithoutDataWithZero()
    {
        var setup = await ArrangeAsync("FIN-SER");
        await AddPaymentAsync(setup, 700_000, new(2026, 7, 15));
        var owner = await HierarchyTestSupport.TokenAsync(setup.Owner);

        using var series = await PostAsync(owner, Series, new { months = 3, to = s_to });

        var months = series.RootElement.GetProperty("months").EnumerateArray().ToList();
        months
            .Select(m => m.GetProperty("month").GetString())
            .ShouldBe(["2026-07", "2026-08", "2026-09"]);
        months.Select(m => Long(m.GetProperty("revenue"), "net")).ShouldBe([700_000, 0, 0]);
    }

    [Test]
    public async Task DebtShouldCountOnlyIssuedInvoicesAndDropCancelledAndDraftOnes()
    {
        var setup = await ArrangeAsync("FIN-DEBT");
        await InvoiceAsync(setup, "R101", 700_000, Today.AddDays(-1));
        await InvoiceAsync(setup, "R102", 300_000, Today.AddDays(5));
        await InvoiceAsync(
            setup,
            "R103",
            900_000,
            Today.AddDays(-40),
            status: InvoiceStatus.Cancelled
        );
        var draftRoom = await AddRoomAsync(setup.Property.Id, "R104");
        var pending = await PendingAsync(setup, draftRoom, "Chủ R104", "Bạn R104");
        var active = await ActiveAsync(setup, pending, Start);
        using (
            var drafted = await Tenants.TenantTestSupport.CreateAsync(
                setup.Manager,
                setup.Property.Id,
                new
                {
                    month = Today.ToString("yyyy-MM"),
                    contractIds = new[] { active.ContractId },
                },
                route: $"{Base(setup)}/invoices/drafts"
            )
        )
        {
            drafted.StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        using var json = await PostAsync(setup.Manager, Summary, Period());

        Long(Totals(json), "debt", "outstanding").ShouldBe(1_000_000);
        Long(Totals(json), "debt", "overdue").ShouldBe(700_000);
        Long(Totals(json), "debt", "notYetDue").ShouldBe(300_000);
        Long(Totals(json), "debt", "invoiceCount").ShouldBe(2);
        ShouldReconcile(json);
    }

    [Test]
    public async Task OverdueShouldSplitIntoBucketsAtTheDayEdgesAndRankRoomsByDebt()
    {
        var setup = await ArrangeAsync("FIN-BKT");
        var a = await InvoiceAsync(setup, "R101", 300_000, Today.AddDays(-7));
        var b = await InvoiceAsync(setup, "R102", 500_000, Today.AddDays(-30));
        await InvoiceAsync(setup, "R103", 200_000, Today.AddDays(-31));
        await InvoiceAsync(setup, "R104", 400_000, Today);
        await InvoiceAsync(setup, "R106", 150_000, Today.AddDays(-8));
        await InvoiceAsync(
            setup,
            "R105",
            100_000,
            Today.AddDays(-9),
            status: InvoiceStatus.Cancelled
        );
        await MoveInvoiceToRoomAsync(b.InvoiceId, setup.RoomId, "R101");
        var owner = await HierarchyTestSupport.TokenAsync(setup.Owner);

        using var json = await PostAsync(setup.Manager, Breakdown, new { });
        using var ownerJson = await PostAsync(owner, Breakdown, new { });

        var root = json.RootElement;
        Long(root, "debt", "outstanding").ShouldBe(1_550_000);
        Long(root, "debt", "overdue").ShouldBe(1_150_000);
        Long(root, "debt", "notYetDue").ShouldBe(400_000);
        Long(root, "overdue", "days1To7").ShouldBe(300_000);
        Long(root, "overdue", "days8To30").ShouldBe(650_000);
        Long(root, "overdue", "over30Days").ShouldBe(200_000);
        (
            Long(root, "overdue", "days1To7")
            + Long(root, "overdue", "days8To30")
            + Long(root, "overdue", "over30Days")
        ).ShouldBe(Long(root, "debt", "overdue"));
        var rooms = root.GetProperty("topRooms").EnumerateArray().ToList();
        rooms
            .Select(room => room.GetProperty("roomCode").GetString())
            .ShouldBe(["R101", "R104", "R103", "R106"]);
        rooms
            .Select(room => room.GetProperty("outstanding").GetInt64())
            .ShouldBe([800_000, 400_000, 200_000, 150_000]);
        rooms[0].GetProperty("invoiceCount").GetInt32().ShouldBe(2);
        a.InvoiceId.ShouldNotBe(Guid.Empty);
        Long(ownerJson.RootElement, "overdue", "days1To7").ShouldBe(300_000);
    }

    [Test]
    public async Task HeldDepositsOfActiveAndEndedContractsShouldBeCountedAndNeverNettedAgainstDebtOrRevenue()
    {
        var setup = await ArrangeAsync("FIN-DEP");
        await InvoiceAsync(setup, "R101", 600_000, Today.AddDays(-3));
        var ended = await InvoiceAsync(setup, "R102", 400_000, Today.AddDays(-3));
        using (var scope = FunctionalTestSetup.ScopeFactory.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await db
                .Contracts.Where(contract => contract.Id == ended.ContractId)
                .ExecuteUpdateAsync(set =>
                    set.SetProperty(contract => contract.Status, ContractStatus.Ended)
                        .SetProperty(contract => contract.ActualEndDate, (DateOnly?)Today)
                        .SetProperty(contract => contract.ClosureReason, "Hết thuê")
                        .SetProperty(
                            contract => contract.ClosedAt,
                            (DateTimeOffset?)DateTimeOffset.UtcNow
                        )
                        .SetProperty(contract => contract.ClosedBy, (Guid?)setup.Owner)
                );
        }
        var owner = await HierarchyTestSupport.TokenAsync(setup.Owner);

        using var json = await PostAsync(owner, Summary, Period());

        Long(Totals(json), "deposits", "heldCount").ShouldBe(2);
        Long(Totals(json), "deposits", "heldTotal").ShouldBe(2 * Agreed);
        Long(Totals(json), "debt", "outstanding").ShouldBe(1_000_000);
        Long(Totals(json), "revenue", "gross").ShouldBe(0);
    }

    [Test]
    public async Task UnallocatedPaymentsShouldCountTheNetPositiveRemainderOfNonVoidedPaymentsOnly()
    {
        var setup = await ArrangeAsync("FIN-UNA");
        var invoice = await InvoiceAsync(setup, "R101", 5_000_000, Today.AddDays(5));
        var allocatedAt = DateTimeOffset.UtcNow;
        await AddPaymentAsync(
            setup,
            2_000_000,
            new(2026, 9, 2),
            change: payment => payment.Allocate(invoice.InvoiceId, 1_500_000, allocatedAt)
        );
        await AddPaymentAsync(
            setup,
            1_000_000,
            new(2026, 9, 3),
            change: payment => payment.Void("Nhập nhầm", null, allocatedAt, out _)
        );
        await AddPaymentAsync(
            setup,
            1_000_000,
            new(2026, 9, 4),
            change: payment =>
            {
                payment.Allocate(invoice.InvoiceId, 600_000, allocatedAt);
                Refund(payment, 400_000, new(2026, 9, 5));
            }
        );
        var owner = await HierarchyTestSupport.TokenAsync(setup.Owner);

        using var json = await PostAsync(owner, Summary, Period());

        Long(Totals(json), "unallocated", "paymentCount").ShouldBe(1);
        Long(Totals(json), "unallocated", "amount").ShouldBe(500_000);
        Long(Totals(json), "debt", "outstanding").ShouldBe(5_000_000 - 2_100_000);
        ShouldReconcile(json);
    }

    [Test]
    public async Task ManagerAndCashierShouldSeeOnlyTheirPropertyAndNeverTheOthersAggregate()
    {
        var own = await ArrangeAsync("FIN-A");
        var other = await ArrangeAsync("FIN-B", own.Owner);
        await AddPaymentAsync(own, 300_000, new(2026, 9, 5));
        await AddPaymentAsync(other, 9_000_000, new(2026, 9, 5));

        foreach (var token in new[] { own.Manager, own.Cashier })
        {
            using var mine = await PostAsync(token, Summary, Period());
            using var outside = await PostAsync(
                token,
                Summary,
                Period(propertyIds: [other.Property.Id])
            );
            using var series = await PostAsync(token, Series, new { months = 1, to = s_to });
            using var breakdown = await PostAsync(token, Breakdown, new { });

            Long(Totals(mine), "revenue", "gross").ShouldBe(300_000);
            mine.RootElement.GetProperty("propertyIds").GetArrayLength().ShouldBe(1);
            Long(Totals(outside), "revenue", "gross").ShouldBe(0);
            outside.RootElement.GetProperty("propertyIds").GetArrayLength().ShouldBe(0);
            Long(series.RootElement.GetProperty("months")[0].GetProperty("revenue"), "gross")
                .ShouldBe(300_000);
            breakdown.RootElement.GetProperty("topRooms").GetArrayLength().ShouldBe(0);
        }
        var owner = await HierarchyTestSupport.TokenAsync(own.Owner);
        using var all = await PostAsync(owner, Summary, Period());
        Long(Totals(all), "revenue", "gross").ShouldBe(9_300_000);
        all.RootElement.GetProperty("properties").GetArrayLength().ShouldBe(2);
        ShouldReconcile(all);
    }

    [Test]
    public async Task InvalidPeriodsAndMonthsShouldFailWithFieldLevelErrors()
    {
        var setup = await ArrangeAsync("FIN-VAL");
        var cases = new (string Route, object Body, string Field)[]
        {
            (Summary, new { }, "from"),
            (Summary, new { from = s_from }, "to"),
            (Summary, new { from = s_to, to = s_from }, "to"),
            (Summary, new { from = new DateOnly(2025, 1, 1), to = s_to }, "to"),
            (Series, new { months = 13 }, "months"),
            (Series, new { months = 0 }, "months"),
            (Breakdown, new { propertyIds = new[] { Guid.Empty } }, "PropertyIds"),
        };

        foreach (var (route, body, field) in cases)
        {
            using var response = await HierarchyTestSupport.SendAsync(
                setup.Manager,
                HttpMethod.Post,
                route,
                body
            );
            using var problem = await Flow.ReadAsync(response, HttpStatusCode.BadRequest);

            problem
                .RootElement.GetProperty("errors")
                .ToString()
                .ShouldContain(field, Case.Insensitive, $"{route} {field}");
        }
    }

    [Test]
    public async Task FinancialRoutesShouldNotBeCachedAndRequireTheFinancialCapability()
    {
        var setup = await ArrangeAsync("FIN-CAP");
        var unrelated = await TestApp.RunAsUserAsync("nobody@local", "Nobody1234!", []);
        var nobody = await HierarchyTestSupport.TokenAsync(unrelated);

        foreach (var route in new[] { Summary, Series, Breakdown })
        {
            using var ok = await HierarchyTestSupport.SendAsync(
                setup.Cashier,
                HttpMethod.Post,
                route,
                route == Summary ? Period() : new { }
            );
            using var denied = await HierarchyTestSupport.SendAsync(
                nobody,
                HttpMethod.Post,
                route,
                route == Summary ? Period() : new { }
            );

            ok.StatusCode.ShouldBe(HttpStatusCode.OK, route);
            ok.Headers.CacheControl!.NoStore.ShouldBeTrue();
            denied.StatusCode.ShouldBe(HttpStatusCode.Forbidden, route);
        }
    }

    private const string RevenueSearch = "/api/v1/reports/financial/revenue/search";
    private const string DebtSearch = "/api/v1/reports/financial/debt/search";
    private const string DepositSearch = "/api/v1/reports/financial/deposits/search";

    /// <summary>Reads every page of a drilldown, two rows at a time, and returns the rows.</summary>
    private static async Task<(List<JsonElement> Rows, int Total, bool OutOfDate)> AllPagesAsync(
        string token,
        string route,
        Func<int, object> body
    )
    {
        var rows = new List<JsonElement>();
        var total = 0;
        var outOfDate = false;
        for (var page = 1; ; page++)
        {
            using var json = await PostAsync(token, route, body(page));
            total = json.RootElement.GetProperty("totalCount").GetInt32();
            outOfDate |= json.RootElement.GetProperty("outOfDate").GetBoolean();
            var items = json
                .RootElement.GetProperty("items")
                .EnumerateArray()
                .Select(i => i.Clone())
                .ToList();
            rows.AddRange(items);
            if (items.Count == 0 || rows.Count >= total)
            {
                return (rows, total, outOfDate);
            }
        }
    }

    [Test]
    public async Task DrilldownPagesShouldAddUpToTheSummaryFigures()
    {
        var setup = await ArrangeAsync("FIN-DRILL");
        var invoice = await InvoiceAsync(
            setup,
            "R101",
            900_000,
            Today.AddDays(-10),
            new(2026, 9, 3)
        );
        await InvoiceAsync(setup, "R102", 400_000, Today.AddDays(-2), new(2026, 9, 4));
        await InvoiceAsync(setup, "R103", 100_000, Today.AddDays(6));
        var allocatedAt = DateTimeOffset.UtcNow;
        await AddPaymentAsync(
            setup,
            700_000,
            new(2026, 9, 2),
            change: payment =>
            {
                payment.Allocate(invoice.InvoiceId, 300_000, allocatedAt);
                Refund(payment, 100_000, new(2026, 9, 9));
            }
        );
        await AddPaymentAsync(setup, 250_000, new(2026, 9, 12), PaymentMethod.BankTransfer);
        await AddPaymentAsync(setup, 80_000, new(2026, 9, 14));
        var owner = await HierarchyTestSupport.TokenAsync(setup.Owner);
        var scoped = new[] { setup.Property.Id };

        using var summary = await PostAsync(owner, Summary, Period(propertyIds: scoped));
        var generatedAt = summary.RootElement.GetProperty("generatedAt").GetString();
        object Body(int page, string? kind = null) =>
            new
            {
                propertyIds = scoped,
                from = s_from,
                to = s_to,
                kind,
                generatedAt,
                page,
                pageSize = 2,
            };

        var collected = await AllPagesAsync(owner, RevenueSearch, page => Body(page));
        collected
            .Rows.Where(row => row.GetProperty("kind").GetString() == "collected")
            .Sum(row => row.GetProperty("amount").GetInt64())
            .ShouldBe(Long(Totals(summary), "revenue", "gross"));
        collected
            .Rows.Where(row => row.GetProperty("kind").GetString() == "refunded")
            .Sum(row => row.GetProperty("amount").GetInt64())
            .ShouldBe(Long(Totals(summary), "revenue", "refunded"));
        collected
            .Rows.Select(row => row.GetProperty("id").GetGuid())
            .Distinct()
            .Count()
            .ShouldBe(collected.Total);
        collected.OutOfDate.ShouldBeFalse();

        var invoiced = await AllPagesAsync(owner, RevenueSearch, page => Body(page, "invoiced"));
        invoiced
            .Rows.Sum(row => row.GetProperty("amount").GetInt64())
            .ShouldBe(Long(Totals(summary), "invoiced"));

        var unallocated = await AllPagesAsync(
            owner,
            RevenueSearch,
            page => Body(page, "unallocated")
        );
        unallocated.Total.ShouldBe((int)Long(Totals(summary), "unallocated", "paymentCount"));
        unallocated
            .Rows.Sum(row => row.GetProperty("amount").GetInt64())
            .ShouldBe(Long(Totals(summary), "unallocated", "amount"));

        var debt = await AllPagesAsync(
            owner,
            DebtSearch,
            page => new
            {
                propertyIds = scoped,
                generatedAt,
                page,
                pageSize = 2,
            }
        );
        debt.Rows.Sum(row => row.GetProperty("outstanding").GetInt64())
            .ShouldBe(Long(Totals(summary), "debt", "outstanding"));
        debt.Rows.Where(row => row.GetProperty("overdue").GetBoolean())
            .Sum(row => row.GetProperty("outstanding").GetInt64())
            .ShouldBe(Long(Totals(summary), "debt", "overdue"));
        debt.Rows.Select(row => row.GetProperty("dueDate").GetString())
            .ShouldBe(debt.Rows.Select(row => row.GetProperty("dueDate").GetString()).Order());

        var deposits = await AllPagesAsync(
            owner,
            DepositSearch,
            page => new
            {
                propertyIds = scoped,
                generatedAt,
                page,
                pageSize = 2,
            }
        );
        deposits.Total.ShouldBe((int)Long(Totals(summary), "deposits", "heldCount"));
        deposits
            .Rows.Sum(row => row.GetProperty("amount").GetInt64())
            .ShouldBe(Long(Totals(summary), "deposits", "heldTotal"));
    }

    [Test]
    public async Task DebtDrilldownShouldFilterOneBucketAndOneRoomLikeTheBreakdown()
    {
        var setup = await ArrangeAsync("FIN-BKT");
        await InvoiceAsync(setup, "R101", 300_000, Today.AddDays(-7));
        await InvoiceAsync(setup, "R102", 500_000, Today.AddDays(-8));
        await InvoiceAsync(setup, "R103", 200_000, Today.AddDays(-30));
        await InvoiceAsync(setup, "R104", 100_000, Today.AddDays(-31));
        var owner = await HierarchyTestSupport.TokenAsync(setup.Owner);
        using var breakdown = await PostAsync(owner, Breakdown, new { });

        foreach (
            var (bucket, name) in new[]
            {
                ("days_1_7", "days1To7"),
                ("days_8_30", "days8To30"),
                ("over_30", "over30Days"),
            }
        )
        {
            var rows = await AllPagesAsync(
                owner,
                DebtSearch,
                page => new
                {
                    bucket,
                    page,
                    pageSize = 2,
                }
            );
            rows.Rows.Sum(row => row.GetProperty("outstanding").GetInt64())
                .ShouldBe(Long(breakdown.RootElement, "overdue", name));
        }

        var top = breakdown.RootElement.GetProperty("topRooms")[0];
        var room = await AllPagesAsync(
            owner,
            DebtSearch,
            page => new
            {
                roomId = top.GetProperty("roomId").GetGuid(),
                page,
                pageSize = 2,
            }
        );
        room.Rows.Sum(row => row.GetProperty("outstanding").GetInt64())
            .ShouldBe(top.GetProperty("outstanding").GetInt64());
    }

    [Test]
    public async Task DrilldownsShouldStayInScopeAllowTheCashierAndFlagChangedData()
    {
        var own = await ArrangeAsync("FIN-DS-A");
        var other = await ArrangeAsync("FIN-DS-B", own.Owner);
        await AddPaymentAsync(own, 300_000, new(2026, 9, 5));
        await AddPaymentAsync(other, 9_000_000, new(2026, 9, 5));
        await InvoiceAsync(other, "R101", 777_000, Today.AddDays(-3));

        foreach (var token in new[] { own.Manager, own.Cashier })
        {
            using var revenue = await PostAsync(
                token,
                RevenueSearch,
                new { from = s_from, to = s_to }
            );
            using var outside = await PostAsync(
                token,
                DebtSearch,
                new { propertyIds = new[] { other.Property.Id } }
            );
            using var deposits = await PostAsync(token, DepositSearch, new { });

            revenue.RootElement.GetProperty("totalCount").GetInt32().ShouldBe(1);
            revenue
                .RootElement.GetProperty("items")[0]
                .GetProperty("amount")
                .GetInt64()
                .ShouldBe(300_000);
            outside.RootElement.GetProperty("totalCount").GetInt32().ShouldBe(0);
            deposits
                .RootElement.GetProperty("items")
                .EnumerateArray()
                .All(row => row.GetProperty("propertyId").GetGuid() == own.Property.Id)
                .ShouldBeTrue();
        }

        var owner = await HierarchyTestSupport.TokenAsync(own.Owner);
        var before = DateTimeOffset.UtcNow.AddMinutes(-5);
        using var stale = await PostAsync(
            owner,
            RevenueSearch,
            new
            {
                from = s_from,
                to = s_to,
                generatedAt = before,
            }
        );
        stale.RootElement.GetProperty("outOfDate").GetBoolean().ShouldBeTrue();
        using var fresh = await PostAsync(
            owner,
            RevenueSearch,
            new
            {
                from = s_from,
                to = s_to,
                generatedAt = DateTimeOffset.UtcNow.AddMinutes(5),
            }
        );
        fresh.RootElement.GetProperty("outOfDate").GetBoolean().ShouldBeFalse();
    }

    [Test]
    public async Task DrilldownsShouldRejectBadFiltersAndOversizedPages()
    {
        var setup = await ArrangeAsync("FIN-DV");
        var owner = await HierarchyTestSupport.TokenAsync(setup.Owner);

        foreach (
            var (route, body) in new (string, object)[]
            {
                (
                    RevenueSearch,
                    new
                    {
                        kind = "bogus",
                        from = s_from,
                        to = s_to,
                    }
                ),
                (RevenueSearch, new { from = s_from }),
                (
                    RevenueSearch,
                    new
                    {
                        from = s_from,
                        to = s_to,
                        pageSize = 101,
                    }
                ),
                (DebtSearch, new { bucket = "bogus" }),
                (DebtSearch, new { pageSize = 101 }),
                (DepositSearch, new { pageSize = 0 }),
            }
        )
        {
            using var response = await HierarchyTestSupport.SendAsync(
                owner,
                HttpMethod.Post,
                route,
                body
            );
            response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        }
    }

    private static void ShouldBePropertyContiguous(IEnumerable<JsonElement> rows, string name)
    {
        var order = rows.Select(row => row.GetProperty("propertyId").GetGuid()).ToList();
        order.Distinct().Count().ShouldBeGreaterThan(1, $"{name} needs two Properties");
        order
            .Where((id, index) => index == 0 || id != order[index - 1])
            .Count()
            .ShouldBe(order.Distinct().Count(), $"{name} rows of one Property must be adjacent");
        // Every row carries the name of its Property, the same for all rows of one code.
        rows.GroupBy(row => row.GetProperty("propertyCode").GetString())
            .ShouldAllBe(group =>
                group.Select(row => row.GetProperty("propertyName").GetString()).Distinct().Count()
                    == 1
                && !string.IsNullOrWhiteSpace(group.First().GetProperty("propertyName").GetString())
            );
    }

    [Test]
    public async Task DrilldownsShouldListOnePropertyAfterAnotherAcrossPagesAndLinkEveryRowToItsPayment()
    {
        var first = await ArrangeAsync("FIN-ORD-A");
        var second = await ArrangeAsync("FIN-ORD-B", first.Owner);
        // Dates alternate between the Properties, so a date-first order would interleave them.
        var paymentA1 = await AddPaymentAsync(first, 100_000, new(2026, 9, 3));
        var paymentB1 = await AddPaymentAsync(
            second,
            200_000,
            new(2026, 9, 4),
            change: payment => Refund(payment, 50_000, new(2026, 9, 10))
        );
        var paymentA2 = await AddPaymentAsync(first, 300_000, new(2026, 9, 5));
        var paymentB2 = await AddPaymentAsync(second, 400_000, new(2026, 9, 6));
        await InvoiceAsync(first, "R101", 500_000, Today.AddDays(-9), new(2026, 9, 7));
        await InvoiceAsync(second, "R101", 600_000, Today.AddDays(-12), new(2026, 9, 8));
        await InvoiceAsync(first, "R102", 700_000, Today.AddDays(-5), new(2026, 9, 9));
        await InvoiceAsync(second, "R102", 800_000, Today.AddDays(-3), new(2026, 9, 11));
        var owner = await HierarchyTestSupport.TokenAsync(first.Owner);
        var both = new[] { first.Property.Id, second.Property.Id };

        var revenue = await AllPagesAsync(
            owner,
            RevenueSearch,
            page => new
            {
                propertyIds = both,
                from = s_from,
                to = s_to,
                page,
                pageSize = 2,
            }
        );
        var invoiced = await AllPagesAsync(
            owner,
            RevenueSearch,
            page => new
            {
                propertyIds = both,
                from = s_from,
                to = s_to,
                kind = "invoiced",
                page,
                pageSize = 1,
            }
        );
        var unallocated = await AllPagesAsync(
            owner,
            RevenueSearch,
            page => new
            {
                propertyIds = both,
                kind = "unallocated",
                page,
                pageSize = 1,
            }
        );
        var debt = await AllPagesAsync(
            owner,
            DebtSearch,
            page => new
            {
                propertyIds = both,
                page,
                pageSize = 1,
            }
        );
        var deposits = await AllPagesAsync(
            owner,
            DepositSearch,
            page => new
            {
                propertyIds = both,
                page,
                pageSize = 1,
            }
        );

        ShouldBePropertyContiguous(revenue.Rows, "revenue");
        ShouldBePropertyContiguous(invoiced.Rows, "invoiced");
        ShouldBePropertyContiguous(unallocated.Rows, "unallocated");
        ShouldBePropertyContiguous(debt.Rows, "debt");
        ShouldBePropertyContiguous(deposits.Rows, "deposits");
        revenue
            .Rows.Select(row => row.GetProperty("propertyCode").GetString())
            .First()
            .ShouldBe("FIN-ORD-A");
        foreach (var row in revenue.Rows.Concat(unallocated.Rows))
        {
            var kind = row.GetProperty("kind").GetString();
            var paymentId = row.GetProperty("paymentId").GetGuid();
            if (kind == "refunded")
            {
                paymentId.ShouldBe(paymentB1.Id);
                row.GetProperty("id").GetGuid().ShouldNotBe(paymentId);
            }
            else
            {
                paymentId.ShouldBe(row.GetProperty("id").GetGuid());
            }
        }
        revenue.Rows.Count(row => row.GetProperty("kind").GetString() == "refunded").ShouldBe(1);
        unallocated
            .Rows.Select(row => row.GetProperty("paymentId").GetGuid())
            .ShouldBe([paymentA1.Id, paymentA2.Id, paymentB1.Id, paymentB2.Id], ignoreOrder: true);
        invoiced.Rows.Count.ShouldBe(4);
        invoiced.Rows.ShouldAllBe(row =>
            row.GetProperty("paymentId").ValueKind == JsonValueKind.Null
        );
    }

    /// <summary>Returns each time in turn, then the last one, as a clock crossing midnight.</summary>
    private sealed class SteppingClock(params DateTimeOffset[] times) : TimeProvider
    {
        private int _next;

        public override DateTimeOffset GetUtcNow() => times[Math.Min(_next++, times.Length - 1)];
    }

    [Test]
    public async Task DebtDrilldownShouldUseTheBusinessDateOfItsOwnSnapshotAcrossMidnight()
    {
        var setup = await ArrangeAsync("FIN-MID");
        await InvoiceAsync(setup, "R101", 300_000, Today);
        // The first reading of the clock is one second before local midnight and any later one after.
        var midnight = new DateTimeOffset(
            Today.AddDays(1).ToDateTime(TimeOnly.MinValue),
            TimeSpan.FromHours(7)
        );
        var clock = new SteppingClock(midnight.AddSeconds(-1), midnight.AddSeconds(1));
        var access = new CurrentAccess();
        access.SetScope(new PropertyScope(true, new HashSet<Guid>()));
        using var services = FunctionalTestSetup.ScopeFactory.CreateScope();
        var handler = new SearchFinancialDebtQueryHandler(
            services.ServiceProvider.GetRequiredService<IApplicationDbContext>(),
            access,
            clock
        );

        var page = await handler.Handle(
            new SearchFinancialDebtQuery { PropertyIds = [setup.Property.Id] },
            CancellationToken.None
        );

        var row = page.Value.Items.Single();
        BusinessCalendar.Today(page.Value.GeneratedAt).ShouldBe(Today);
        row.Overdue.ShouldBe(BusinessCalendar.Today(page.Value.GeneratedAt) > row.DueDate);
    }
}
