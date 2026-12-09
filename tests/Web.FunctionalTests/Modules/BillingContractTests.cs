using System.Text.Json.Nodes;

namespace BHMS_Backend.Web.FunctionalTests.Modules;

public sealed class BillingContractTests
{
    private static async Task<JsonObject> PathsAsync()
    {
        await using var factory = new ProblemDetailsWebApiFactory();
        using var client = factory.CreateClient();
        var document = JsonNode.Parse(await client.GetStringAsync("/openapi/v1.json"))!;
        return document["paths"]!.AsObject();
    }

    private static string[] Methods(JsonObject paths, string path) =>
        [.. paths[path]!.AsObject().Select(operation => operation.Key)];

    [Test]
    public async Task OpenApiShouldExposeTheInvoiceRoutesUnderTheProperty()
    {
        var paths = await PathsAsync();
        const string prefix = "/api/v1/properties/{propertyId}/invoices";

        paths
            .Select(pair => pair.Key)
            .Where(path => path.StartsWith(prefix, StringComparison.Ordinal))
            .ShouldBe(
                [
                    $"{prefix}/drafts",
                    $"{prefix}/settlement",
                    $"{prefix}/search",
                    $"{prefix}/{{invoiceId}}",
                    $"{prefix}/{{invoiceId}}/issue",
                    $"{prefix}/{{invoiceId}}/cancel",
                    $"{prefix}/{{invoiceId}}/adjustments",
                    $"{prefix}/{{invoiceId}}/cancel-issued",
                ],
                ignoreOrder: true
            );
        Methods(paths, $"{prefix}/{{invoiceId}}").ShouldBe(["get", "put"], ignoreOrder: true);
        Methods(paths, $"{prefix}/drafts").ShouldBe(["post"]);
        Methods(paths, $"{prefix}/{{invoiceId}}/cancel-issued").ShouldBe(["post"]);
    }

    [Test]
    public async Task OpenApiShouldExposeThePaymentAndDebtRoutesUnderTheProperty()
    {
        var paths = await PathsAsync();
        const string payments = "/api/v1/properties/{propertyId}/payments";
        const string debt = "/api/v1/properties/{propertyId}/debt";

        paths
            .Select(pair => pair.Key)
            .Where(path =>
                path.StartsWith(payments, StringComparison.Ordinal)
                || path.StartsWith(debt, StringComparison.Ordinal)
            )
            .ShouldBe(
                [
                    payments,
                    $"{payments}/search",
                    $"{payments}/totals",
                    $"{payments}/{{paymentId}}",
                    $"{payments}/{{paymentId}}/allocations",
                    $"{payments}/{{paymentId}}/allocations/{{allocationId}}/reverse",
                    $"{payments}/{{paymentId}}/void",
                    $"{payments}/{{paymentId}}/refunds",
                    $"{debt}/search",
                    $"{debt}/totals",
                ],
                ignoreOrder: true
            );
        Methods(paths, payments).ShouldBe(["post"]);
        Methods(paths, $"{payments}/{{paymentId}}").ShouldBe(["get"]);
    }
}
