using System.Text.Json.Nodes;

namespace BHMS_Backend.Web.FunctionalTests.Modules;

public sealed class ReportContractTests
{
    [Test]
    public async Task OpenApiShouldExposeTheOperationalReportRoutesAsBodyPosts()
    {
        await using var factory = new ProblemDetailsWebApiFactory();
        using var client = factory.CreateClient();
        var document = JsonNode.Parse(await client.GetStringAsync("/openapi/v1.json"))!;
        var paths = document["paths"]!.AsObject();

        var routes = paths
            .Select(pair => pair.Key)
            .Where(path => path.StartsWith("/api/v1/reports", StringComparison.Ordinal))
            .ToArray();

        routes.ShouldBe(
            [
                "/api/v1/reports/operational/summary",
                "/api/v1/reports/operational/rooms/search",
                "/api/v1/reports/operational/contracts/search",
                "/api/v1/reports/operational/occupants/search",
                "/api/v1/reports/financial/summary",
                "/api/v1/reports/financial/revenue-series",
                "/api/v1/reports/financial/debt-breakdown",
                "/api/v1/reports/financial/revenue/search",
                "/api/v1/reports/financial/debt/search",
                "/api/v1/reports/financial/deposits/search",
            ],
            ignoreOrder: true
        );
        foreach (var route in routes)
        {
            var operations = paths[route]!.AsObject();
            operations.Select(operation => operation.Key).ShouldBe(["post"]);
            var post = operations["post"]!;
            post["summary"]!.GetValue<string>().ShouldNotBeNullOrWhiteSpace();
            post["requestBody"]!["content"]!["application/json"]!["schema"]!["$ref"]!
                .GetValue<string>()
                .ShouldStartWith("#/components/schemas/");
        }
        var schemas = document["components"]!["schemas"]!;
        schemas["OperationalSummaryRequest"]!["properties"]!
            .AsObject()
            .Select(field => field.Key)
            .ShouldBe(["propertyIds"]);
        schemas["SearchOperationalContractsRequest"]!["properties"]!
            .AsObject()
            .Select(field => field.Key)
            .ShouldBe(
                ["propertyIds", "roomId", "startFrom", "startTo", "endingSoon", "page", "pageSize"],
                ignoreOrder: true
            );
    }
}
