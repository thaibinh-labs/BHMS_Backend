using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using BHMS_Backend.Web.Contracts;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace BHMS_Backend.Web.FunctionalTests.Modules;

public sealed class TenantContractTests
{
    private const string Prefix = "/api/v1/properties/{propertyId}/tenants";

    [Test]
    public async Task OpenApiShouldExposeOnlyTheTenantRoutes()
    {
        await using var factory = new ProblemDetailsWebApiFactory();
        using var client = factory.CreateClient();
        var document = JsonNode.Parse(await client.GetStringAsync("/openapi/v1.json"))!;
        var paths = document["paths"]!.AsObject();
        paths
            .Select(pair => pair.Key)
            .Where(path => path.Contains("tenant", StringComparison.OrdinalIgnoreCase))
            .ShouldBe(
                [
                    Prefix,
                    Prefix + "/search",
                    Prefix + "/{tenantId}",
                    Prefix + "/{tenantId}/link",
                    Prefix + "/{tenantId}/end-link",
                    Prefix + "/{tenantId}/deactivate",
                    Prefix + "/{tenantId}/reactivate",
                    Prefix + "/{tenantId}/contract-roles",
                    Prefix + "/{tenantId}/occupancies",
                    Prefix + "/{tenantId}/attachments/{side}",
                    "/api/v1/tenants/search",
                ],
                ignoreOrder: true
            );
        paths[Prefix]!.AsObject().Select(operation => operation.Key).ShouldBe(["post"]);
        paths[Prefix + "/search"]!.AsObject().Select(operation => operation.Key).ShouldBe(["post"]);
        paths[Prefix + "/{tenantId}"]!
            .AsObject()
            .Select(operation => operation.Key)
            .ShouldBe(["get", "put"], ignoreOrder: true);
        // Search criteria travel in the body, never as query parameters.
        paths[Prefix + "/search"]!["post"]!["parameters"]!
            .AsArray()
            .Select(parameter => parameter!["in"]!.GetValue<string>())
            .ShouldAllBe(location => location == "path");
        paths["/api/v1/tenants/search"]!
            .AsObject()
            .Select(operation => operation.Key)
            .ShouldBe(["post"]);
        foreach (var action in new[] { "link", "end-link" })
        {
            paths[Prefix + "/{tenantId}/" + action]!
                .AsObject()
                .Select(operation => operation.Key)
                .ShouldBe(["post"]);
        }
        paths[Prefix + "/{tenantId}/attachments/{side}"]!
            .AsObject()
            .Select(operation => operation.Key)
            .ShouldBe(["get", "put", "delete"], ignoreOrder: true);
        var create = paths[Prefix]!["post"]!;
        create["responses"]!.AsObject().ContainsKey("429").ShouldBeTrue();
        create["responses"]!["201"]!["content"]!["application/json"]!["schema"]!["$ref"]!
            .GetValue<string>()
            .ShouldBe("#/components/schemas/TenantCreatedResponse");
        var update = paths[Prefix + "/{tenantId}"]!["put"]!;
        update["responses"]!["200"]!["content"]!["application/json"]!["schema"]!["$ref"]!
            .GetValue<string>()
            .ShouldBe("#/components/schemas/TenantUpdatedResponse");
        document["components"]!["schemas"]!["TenantResponse"]!["properties"]!
            .AsObject()
            .ContainsKey("canReadSensitive")
            .ShouldBeFalse();
    }

    [TestCase("POST", "")]
    [TestCase("POST", "/search")]
    [TestCase("GET", "/0195f0a2-0000-7000-8000-000000000001")]
    [TestCase("PUT", "/0195f0a2-0000-7000-8000-000000000001")]
    [TestCase("POST", "/0195f0a2-0000-7000-8000-000000000001/link")]
    [TestCase("POST", "/0195f0a2-0000-7000-8000-000000000001/end-link")]
    [TestCase("POST", "/0195f0a2-0000-7000-8000-000000000001/deactivate")]
    [TestCase("POST", "/0195f0a2-0000-7000-8000-000000000001/reactivate")]
    [TestCase("GET", "/0195f0a2-0000-7000-8000-000000000001/contract-roles")]
    [TestCase("GET", "/0195f0a2-0000-7000-8000-000000000001/occupancies")]
    [TestCase("GET", "/0195f0a2-0000-7000-8000-000000000001/attachments/front")]
    [TestCase("DELETE", "/0195f0a2-0000-7000-8000-000000000001/attachments/front")]
    public async Task EveryRouteShouldRequireAuthentication(string method, string suffix)
    {
        await using var factory = new ProblemDetailsWebApiFactory();
        using var client = factory.CreateClient(
            new() { BaseAddress = new Uri("https://localhost") }
        );
        using var request = new HttpRequestMessage(
            new HttpMethod(method),
            $"/api/v1/properties/0195f0a2-0000-7000-8000-000000000000/tenants{suffix}"
        );
        if (method is "POST" or "PUT")
        {
            request.Content = new StringContent("{}", Encoding.UTF8, "application/json");
        }
        using var response = await client.SendAsync(request);
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task SensitiveMembersShouldBeAbsentNotNullWithoutPermission(bool canRead)
    {
        await using var factory = new ProblemDetailsWebApiFactory();
        var options = factory
            .Services.GetRequiredService<IOptions<JsonOptions>>()
            .Value.SerializerOptions;
        var response = new TenantResponse(
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            "active",
            1,
            DateTimeOffset.UnixEpoch,
            false,
            "An",
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            canRead,
            null,
            "Hà Nội",
            null,
            null
        );
        using var json = JsonDocument.Parse(JsonSerializer.Serialize(response, options));
        var names = json.RootElement.EnumerateObject().Select(member => member.Name).ToArray();
        names.ShouldNotContain("canReadSensitive");
        names.ShouldContain("phone");
        foreach (var sensitive in new[] { "dateOfBirth", "permanentAddress", "identityDocument" })
        {
            names.Contains(sensitive).ShouldBe(canRead, sensitive);
        }
    }

    [Test]
    public async Task ScopeSearchShouldRequireAuthentication()
    {
        await using var factory = new ProblemDetailsWebApiFactory();
        using var client = factory.CreateClient(
            new() { BaseAddress = new Uri("https://localhost") }
        );
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/tenants/search")
        {
            Content = new StringContent("{}", Encoding.UTF8, "application/json"),
        };

        using var response = await client.SendAsync(request);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }
}
