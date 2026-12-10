using System.Net;
using System.Text.Json;
using BHMS_Backend.Application.FunctionalTests.Contracts;
using BHMS_Backend.Application.FunctionalTests.Properties;
using static BHMS_Backend.Application.FunctionalTests.Billing.BillingTestSupport;
using static BHMS_Backend.Application.FunctionalTests.Tenants.TenantTestSupport;

namespace BHMS_Backend.Application.FunctionalTests.Billing;

public sealed class InvoiceTests : TestBase
{
    private static readonly string s_month = ContractFlow.Today.ToString("yyyy-MM");

    private static string Invoices(Guid propertyId) =>
        $"/api/v1/properties/{propertyId:D}/invoices";

    private static Task<HttpResponseMessage> GenerateAsync(
        string token,
        ContractFlow.Setup setup,
        params Guid[] contractIds
    ) =>
        CreateAsync(
            token,
            setup.Property.Id,
            new { month = s_month, contractIds },
            route: $"{Invoices(setup.Property.Id)}/drafts"
        );

    private static async Task<JsonElement> ResultsAsync(ContractFlow.Setup setup, params Guid[] ids)
    {
        using var response = await GenerateAsync(setup.Manager, setup, ids);
        return (await ReadAsync(response, HttpStatusCode.OK)).GetProperty("results");
    }

    private static async Task<JsonElement> DetailAsync(ContractFlow.Setup setup, Guid invoiceId)
    {
        using var response = await HierarchyTestSupport.SendAsync(
            setup.Manager,
            HttpMethod.Get,
            $"{Invoices(setup.Property.Id)}/{invoiceId:D}"
        );
        return await ReadAsync(response, HttpStatusCode.OK);
    }

    private static async Task<Guid> ActiveContractAsync(
        ContractFlow.Setup setup,
        Guid? roomId = null
    )
    {
        var pending = await ContractFlow.PendingAsync(setup, roomId);
        await ContractFlow.ActiveAsync(setup, pending, ContractFlow.Start);
        return pending.ContractId;
    }

    [Test]
    public async Task AnIssuedInvoiceShouldGetACodeAndBlockASecondInvoiceOfTheMonth()
    {
        var setup = await ContractFlow.ArrangeAsync("INV-ISSUE");
        var contractId = await ActiveContractAsync(setup);

        var result = (await ResultsAsync(setup, contractId))[0];
        result.GetProperty("failure").ValueKind.ShouldBe(JsonValueKind.Null);
        var invoiceId = result.GetProperty("invoiceId").GetGuid();
        var draft = await DetailAsync(setup, invoiceId);
        draft.GetProperty("status").GetString().ShouldBe("draft");
        draft.GetProperty("code").ValueKind.ShouldBe(JsonValueKind.Null);
        draft
            .GetProperty("lines")
            .EnumerateArray()
            .ShouldContain(line => line.GetProperty("kind").GetString() == "rent");

        using (
            var issued = await HierarchyTestSupport.SendAsync(
                setup.Manager,
                HttpMethod.Post,
                $"{Invoices(setup.Property.Id)}/{invoiceId:D}/issue",
                new { version = result.GetProperty("version").GetUInt32() }
            )
        )
        {
            await ReadAsync(issued, HttpStatusCode.OK);
        }
        var detail = await DetailAsync(setup, invoiceId);
        detail.GetProperty("status").GetString().ShouldBe("issued");
        detail.GetProperty("code").GetString().ShouldStartWith("INV-");

        var again = (await ResultsAsync(setup, contractId))[0];
        again.GetProperty("invoiceId").ValueKind.ShouldBe(JsonValueKind.Null);
        again.GetProperty("failure").GetProperty("code").GetString().ShouldBe("already_invoiced");
    }

    [Test]
    public async Task ABatchShouldReportEachContractWithoutStoppingTheOthers()
    {
        var setup = await ContractFlow.ArrangeAsync("INV-BATCH");
        var active = await ActiveContractAsync(setup);
        var otherRoom = await ContractFlow.AddRoomAsync(setup.Property.Id, "P-202");
        var pending = await ContractFlow.PendingAsync(
            setup,
            otherRoom,
            "Lê Văn Cường",
            "Phạm Thị Dung"
        );

        var results = await ResultsAsync(setup, active, pending.ContractId);

        results
            .EnumerateArray()
            .Single(result => result.GetProperty("contractId").GetGuid() == active)
            .GetProperty("invoiceId")
            .ValueKind.ShouldBe(JsonValueKind.String);
        results
            .EnumerateArray()
            .Single(result => result.GetProperty("contractId").GetGuid() == pending.ContractId)
            .GetProperty("failure")
            .GetProperty("code")
            .GetString()
            .ShouldBe("contract_not_active");
    }

    [Test]
    public async Task ACancelledDraftShouldFreeTheMonthAndACashierShouldNotGenerate()
    {
        var setup = await ContractFlow.ArrangeAsync("INV-CANCEL");
        var contractId = await ActiveContractAsync(setup);
        using (var denied = await GenerateAsync(setup.Cashier, setup, contractId))
        {
            denied.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        }

        var result = (await ResultsAsync(setup, contractId))[0];
        using (
            var cancelled = await HierarchyTestSupport.SendAsync(
                setup.Manager,
                HttpMethod.Post,
                $"{Invoices(setup.Property.Id)}/{result.GetProperty("invoiceId").GetGuid():D}/cancel",
                new
                {
                    reason = "Lập lại sau khi chốt điện nước",
                    version = result.GetProperty("version").GetUInt32(),
                }
            )
        )
        {
            await ReadAsync(cancelled, HttpStatusCode.OK);
        }

        var again = (await ResultsAsync(setup, contractId))[0];
        again.GetProperty("failure").ValueKind.ShouldBe(JsonValueKind.Null);
        again
            .GetProperty("invoiceId")
            .GetGuid()
            .ShouldNotBe(result.GetProperty("invoiceId").GetGuid());
    }
}
