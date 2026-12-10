using System.Net;
using System.Text.Json;
using BHMS_Backend.Application.FunctionalTests.Contracts;
using BHMS_Backend.Application.FunctionalTests.Properties;
using static BHMS_Backend.Application.FunctionalTests.Tenants.TenantTestSupport;

namespace BHMS_Backend.Application.FunctionalTests.Billing;

/// <summary>Price set-up shared by the billing tests.</summary>
internal static class BillingTestSupport
{
    private static string Services(Guid propertyId) =>
        $"/api/v1/properties/{propertyId:D}/services";

    internal static async Task<JsonElement> ReadAsync(
        HttpResponseMessage response,
        HttpStatusCode status
    )
    {
        var text = await response.Content.ReadAsStringAsync();
        response.StatusCode.ShouldBe(status, text);
        return JsonDocument.Parse(text).RootElement;
    }

    /// <summary>
    /// Creates a service with its default series and publishes one version on it, returning the
    /// service id.
    /// </summary>
    internal static async Task<Guid> PricedServiceAsync(
        ContractFlow.Setup setup,
        string code,
        string category,
        string startMonth,
        object price
    )
    {
        var propertyId = setup.Property.Id;
        Guid serviceId;
        using (
            var created = await CreateAsync(
                setup.Manager,
                propertyId,
                new
                {
                    code,
                    name = code,
                    category,
                    seriesName = "Giá chung",
                    timing = "arrears",
                },
                route: Services(propertyId)
            )
        )
        {
            serviceId = (await ReadAsync(created, HttpStatusCode.Created))
                .GetProperty("id")
                .GetGuid();
        }
        using var list = await HierarchyTestSupport.SendAsync(
            setup.Manager,
            HttpMethod.Get,
            Services(propertyId)
        );
        var seriesId = (await ReadAsync(list, HttpStatusCode.OK))
            .EnumerateArray()
            .Single(service => service.GetProperty("id").GetGuid() == serviceId)
            .GetProperty("series")[0]
            .GetProperty("id")
            .GetGuid();
        var body = JsonSerializer.SerializeToNode(price)!.AsObject();
        body["startMonth"] = startMonth;
        using var version = await HierarchyTestSupport.SendAsync(
            setup.Manager,
            HttpMethod.Post,
            $"{Services(propertyId)}/{serviceId:D}/series/{seriesId:D}/versions",
            body
        );
        var draft = await ReadAsync(version, HttpStatusCode.Created);
        using var published = await HierarchyTestSupport.SendAsync(
            setup.Manager,
            HttpMethod.Post,
            $"{Services(propertyId)}/{serviceId:D}/versions/{draft.GetProperty("id").GetGuid():D}/publish",
            new { version = draft.GetProperty("version").GetUInt32() }
        );
        await ReadAsync(published, HttpStatusCode.OK);
        return serviceId;
    }

    internal sealed record Issued(
        Guid ContractId,
        uint ContractVersion,
        Guid InvoiceId,
        long Total
    );

    internal static string Base(ContractFlow.Setup setup) =>
        $"/api/v1/properties/{setup.Property.Id:D}";

    internal static async Task<JsonElement> SendAsync(
        string token,
        HttpMethod method,
        string route,
        object? body,
        HttpStatusCode expected = HttpStatusCode.OK
    )
    {
        using var response = await HierarchyTestSupport.SendAsync(token, method, route, body);
        return await ReadAsync(response, expected);
    }

    /// <summary>An active Contract on its own Room with its issued invoice of the current month.</summary>
    internal static async Task<Issued> IssuedAsync(
        ContractFlow.Setup setup,
        Guid roomId,
        string holder,
        string roommate
    )
    {
        var pending = await ContractFlow.PendingAsync(setup, roomId, holder, roommate);
        var active = await ContractFlow.ActiveAsync(setup, pending, ContractFlow.Start);
        using var generated = await CreateAsync(
            setup.Manager,
            setup.Property.Id,
            new
            {
                month = ContractFlow.Today.ToString("yyyy-MM"),
                contractIds = new[] { active.ContractId },
            },
            route: $"{Base(setup)}/invoices/drafts"
        );
        var result = (await ReadAsync(generated, HttpStatusCode.OK)).GetProperty("results")[0];
        var invoiceId = result.GetProperty("invoiceId").GetGuid();
        await SendAsync(
            setup.Manager,
            HttpMethod.Post,
            $"{Base(setup)}/invoices/{invoiceId:D}/issue",
            new { version = result.GetProperty("version").GetUInt32() }
        );
        var detail = await SendAsync(
            setup.Manager,
            HttpMethod.Get,
            $"{Base(setup)}/invoices/{invoiceId:D}",
            null
        );
        return new(
            active.ContractId,
            active.Version,
            invoiceId,
            detail.GetProperty("total").GetInt64()
        );
    }

    internal static Task<HttpResponseMessage> RecordAsync(
        string token,
        ContractFlow.Setup setup,
        Guid? contractId,
        long amount,
        params object[] allocations
    ) =>
        CreateAsync(
            token,
            setup.Property.Id,
            new
            {
                contractId,
                amount,
                paymentDate = ContractFlow.Today,
                method = "bank_transfer",
                reference = "FT-001",
                allocations,
            },
            route: $"{Base(setup)}/payments"
        );
}
