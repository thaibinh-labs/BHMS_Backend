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
}
