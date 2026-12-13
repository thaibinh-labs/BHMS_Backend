using System.Net;
using System.Text;
using System.Text.Json.Nodes;

namespace BHMS_Backend.Web.FunctionalTests.Modules;

public sealed class SearchContractTests
{
    private const string Route = "/api/v1/search";

    [Test]
    public async Task OpenApiShouldExposeOneBodyPostWithTheTermRequired()
    {
        await using var factory = new ProblemDetailsWebApiFactory();
        using var client = factory.CreateClient();
        var document = JsonNode.Parse(await client.GetStringAsync("/openapi/v1.json"))!;
        var paths = document["paths"]!.AsObject();

        paths
            .Select(pair => pair.Key)
            .Where(path => path.StartsWith(Route, StringComparison.Ordinal))
            .Select(path => path.TrimEnd('/'))
            .ShouldBe([Route]);
        var operations = paths.Single(pair => pair.Key.TrimEnd('/') == Route).Value!.AsObject();
        operations.Select(operation => operation.Key).ShouldBe(["post"]);
        var post = operations["post"]!;
        post["summary"]!.GetValue<string>().ShouldNotBeNullOrWhiteSpace();
        post["responses"]!.AsObject().ContainsKey("429").ShouldBeTrue();
        // The term is personal data, so it travels in the body and never as a parameter.
        (post["parameters"]?.AsArray() ?? []).ShouldBeEmpty();
        var schema = document["components"]!["schemas"]!["SearchRequest"]!;
        schema["properties"]!
            .AsObject()
            .Select(field => field.Key)
            .ShouldBe(["term", "kinds", "pageSize", "debtState"], ignoreOrder: true);
        schema["required"]!.AsArray().Select(name => name!.GetValue<string>()).ShouldBe(["term"]);
    }

    [Test]
    public async Task SearchShouldRequireAuthentication()
    {
        await using var factory = new ProblemDetailsWebApiFactory();
        using var client = factory.CreateClient(
            new() { BaseAddress = new Uri("https://localhost") }
        );
        using var request = new HttpRequestMessage(HttpMethod.Post, Route)
        {
            Content = new StringContent("{\"term\":\"R101\"}", Encoding.UTF8, "application/json"),
        };

        using var response = await client.SendAsync(request);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Test]
    public async Task SearchShouldNotAcceptTheTermInTheUrl()
    {
        await using var factory = new ProblemDetailsWebApiFactory();
        using var client = factory.CreateClient(
            new() { BaseAddress = new Uri("https://localhost") }
        );

        using var response = await client.GetAsync(Route + "?term=0901234567");

        response.StatusCode.ShouldBeOneOf(HttpStatusCode.NotFound, HttpStatusCode.MethodNotAllowed);
    }
}
