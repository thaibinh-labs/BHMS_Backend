using System.Text.Json.Nodes;

namespace BHMS_Backend.Web.FunctionalTests.Modules;

public sealed class MeterContractTests
{
    [Test]
    public async Task OpenApiShouldExposeTheMeterRoutesUnderTheProperty()
    {
        await using var factory = new ProblemDetailsWebApiFactory();
        using var client = factory.CreateClient();
        var document = JsonNode.Parse(await client.GetStringAsync("/openapi/v1.json"))!;
        var paths = document["paths"]!.AsObject();
        const string prefix = "/api/v1/properties/{propertyId}/meters";

        paths
            .Select(pair => pair.Key)
            .Where(path => path.StartsWith(prefix, StringComparison.Ordinal))
            .ShouldBe(
                [
                    prefix,
                    $"{prefix}/search",
                    $"{prefix}/{{meterId}}",
                    $"{prefix}/{{meterId}}/status",
                    $"{prefix}/{{meterId}}/replace",
                ],
                ignoreOrder: true
            );
        paths[prefix]!.AsObject().Select(operation => operation.Key).ShouldBe(["post"]);
        paths[$"{prefix}/{{meterId}}"]!
            .AsObject()
            .Select(operation => operation.Key)
            .ShouldBe(["get", "put"], ignoreOrder: true);
        paths[$"{prefix}/{{meterId}}/status"]!
            .AsObject()
            .Select(operation => operation.Key)
            .ShouldBe(["put"]);
        paths[$"{prefix}/{{meterId}}/replace"]!
            .AsObject()
            .Select(operation => operation.Key)
            .ShouldBe(["post"]);
    }
}
