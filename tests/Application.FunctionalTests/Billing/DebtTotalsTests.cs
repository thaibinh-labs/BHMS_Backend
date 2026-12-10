using System.Net;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.FunctionalTests.Contracts;
using BHMS_Backend.Application.FunctionalTests.Properties;
using BHMS_Backend.Application.Payments;
using BHMS_Backend.Application.Payments.Queries;
using BHMS_Backend.Application.Payments.Queries.GetDebtTotals;
using BHMS_Backend.Application.Reports.Common;
using Microsoft.Extensions.DependencyInjection;
using static BHMS_Backend.Application.FunctionalTests.Billing.BillingTestSupport;
using static BHMS_Backend.Application.FunctionalTests.Tenants.TenantTestSupport;

namespace BHMS_Backend.Application.FunctionalTests.Billing;

public sealed class DebtTotalsTests : TestBase
{
    private static async Task<DateOnly> DueDateAsync(ContractFlow.Setup setup, Guid invoiceId) =>
        DateOnly.Parse(
            (
                await SendAsync(
                    setup.Manager,
                    HttpMethod.Get,
                    $"{Base(setup)}/invoices/{invoiceId:D}",
                    null
                )
            )
                .GetProperty("dueDate")
                .GetString()!
        );

    private static async Task<DebtTotalsDto> TotalsAsync(
        ReportScope scope,
        DateOnly today,
        Guid? contractId = null
    )
    {
        using var services = FunctionalTestSetup.ScopeFactory.CreateScope();
        var context = services.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        return await DebtTotals.OfAsync(
            DebtFilter.Open(context, scope, new GetDebtTotalsQuery(Guid.Empty, contractId), today),
            today,
            CancellationToken.None
        );
    }

    [Test]
    public async Task TotalsShouldCountOnlyOpenIssuedDebtAndSplitOverdueStrictlyAfterTheDueDate()
    {
        var setup = await ContractFlow.ArrangeAsync("DEBT-AGG");
        var owner = await HierarchyTestSupport.TokenAsync(setup.Owner);
        var open = await IssuedAsync(setup, setup.RoomId, "Nguyễn Văn An", "Trần Thị Bình");
        var partlyPaid = await IssuedAsync(
            setup,
            await ContractFlow.AddRoomAsync(setup.Property.Id, "A-202"),
            "Lê Văn Cường",
            "Phạm Thị Dung"
        );
        var cancelled = await IssuedAsync(
            setup,
            await ContractFlow.AddRoomAsync(setup.Property.Id, "A-303"),
            "Hoàng Văn Em",
            "Vũ Thị Phương"
        );
        var ended = await IssuedAsync(
            setup,
            await ContractFlow.AddRoomAsync(setup.Property.Id, "A-404"),
            "Đỗ Văn Giang",
            "Bùi Thị Hoa"
        );
        var draftRoom = await ContractFlow.AddRoomAsync(setup.Property.Id, "A-505");
        var draftContract = await ContractFlow.ActiveAsync(
            setup,
            await ContractFlow.PendingAsync(setup, draftRoom, "Mai Văn Khôi", "Ngô Thị Lan"),
            ContractFlow.Start
        );
        using (
            var generated = await CreateAsync(
                setup.Manager,
                setup.Property.Id,
                new
                {
                    month = ContractFlow.Today.ToString("yyyy-MM"),
                    contractIds = new[] { draftContract.ContractId },
                },
                route: $"{Base(setup)}/invoices/drafts"
            )
        )
        {
            await ReadAsync(generated, HttpStatusCode.OK);
        }

        var paid = partlyPaid.Total / 2;
        using (
            var recorded = await RecordAsync(
                setup.Cashier,
                setup,
                partlyPaid.ContractId,
                paid,
                new { invoiceId = partlyPaid.InvoiceId, amount = paid }
            )
        )
        {
            await ReadAsync(recorded, HttpStatusCode.Created);
        }
        await SendAsync(
            owner,
            HttpMethod.Post,
            $"{Base(setup)}/invoices/{cancelled.InvoiceId:D}/cancel-issued",
            new
            {
                reason = "Lập sai",
                version = (
                    await SendAsync(
                        owner,
                        HttpMethod.Get,
                        $"{Base(setup)}/invoices/{cancelled.InvoiceId:D}",
                        null
                    )
                )
                    .GetProperty("version")
                    .GetUInt32(),
            }
        );
        await SendAsync(
            setup.Manager,
            HttpMethod.Post,
            $"{ContractFlow.Route(setup.Property.Id)}/{ended.ContractId:D}/close",
            new
            {
                actualEndDate = ContractFlow.Today,
                roomTarget = "available",
                reason = "Hết thuê",
                version = await ContractFlow.CurrentVersionAsync(
                    setup.Manager,
                    setup,
                    ended.ContractId
                ),
            }
        );

        var owed = new[]
        {
            (Due: await DueDateAsync(setup, open.InvoiceId), Outstanding: open.Total),
            (
                Due: await DueDateAsync(setup, partlyPaid.InvoiceId),
                Outstanding: partlyPaid.Total - paid
            ),
            (Due: await DueDateAsync(setup, ended.InvoiceId), Outstanding: ended.Total),
        };
        var scope = ReportScope.Of(setup.Property.Id);
        var outstanding = owed.Sum(item => item.Outstanding);

        var onTheDueDate = await TotalsAsync(scope, owed.Min(item => item.Due));
        onTheDueDate.InvoiceCount.ShouldBe(3);
        onTheDueDate.Outstanding.ShouldBe(outstanding);
        onTheDueDate.Overdue.ShouldBe(0);

        var today = ContractFlow.Today;
        var now = await TotalsAsync(scope, today);
        now.Overdue.ShouldBe(owed.Where(item => item.Due < today).Sum(item => item.Outstanding));

        var dayAfter = await TotalsAsync(scope, owed.Max(item => item.Due).AddDays(1));
        dayAfter.Overdue.ShouldBe(outstanding);

        var oneContract = await TotalsAsync(scope, today, partlyPaid.ContractId);
        oneContract.InvoiceCount.ShouldBe(1);
        oneContract.Outstanding.ShouldBe(partlyPaid.Total - paid);
    }

    [Test]
    public async Task TotalsShouldSpanOnlyTheSelectedPropertiesInScope()
    {
        var first = await ContractFlow.ArrangeAsync("DEBT-ONE");
        var second = await ContractFlow.ArrangeAsync("DEBT-TWO", first.Owner);
        var inFirst = await IssuedAsync(first, first.RoomId, "Nguyễn Văn An", "Trần Thị Bình");
        var inSecond = await IssuedAsync(second, second.RoomId, "Lê Văn Cường", "Phạm Thị Dung");
        var today = ContractFlow.Today;
        var ids = new[] { first.Property.Id, second.Property.Id };

        var both = await TotalsAsync(
            ReportScope.Resolve(ids, new PropertyScope(false, ids.ToHashSet())),
            today
        );
        var onlyFirst = await TotalsAsync(
            ReportScope.Resolve(ids, new PropertyScope(false, new HashSet<Guid> { ids[0] })),
            today
        );
        var global = await TotalsAsync(
            ReportScope.Resolve([], new PropertyScope(true, new HashSet<Guid>())),
            today
        );

        both.InvoiceCount.ShouldBe(2);
        both.Outstanding.ShouldBe(inFirst.Total + inSecond.Total);
        onlyFirst.InvoiceCount.ShouldBe(1);
        onlyFirst.Outstanding.ShouldBe(inFirst.Total);
        global.Outstanding.ShouldBeGreaterThanOrEqualTo(both.Outstanding);
    }

    [Test]
    public async Task TotalsOfNothingShouldBeZero()
    {
        var setup = await ContractFlow.ArrangeAsync("DEBT-NONE");

        var totals = await TotalsAsync(ReportScope.Of(setup.Property.Id), ContractFlow.Today);

        totals.ShouldBe(new DebtTotalsDto(0, 0, 0));
    }
}
