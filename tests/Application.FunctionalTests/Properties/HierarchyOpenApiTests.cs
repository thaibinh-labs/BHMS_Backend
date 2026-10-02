using System.Net;
using System.Text.Json;

namespace BHMS_Backend.Application.FunctionalTests.Properties;

public sealed class HierarchyOpenApiTests : TestBase
{
    [Test]
    public async Task OpenApiShouldDescribeNestedRoutesAndOnlyTheApprovedHierarchyFields()
    {
        using var response = await FunctionalTestSetup.Client.GetAsync("/openapi/v1.json");
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var paths = document.RootElement.GetProperty("paths");
        foreach (var path in new[]
        {
            "/api/v1/properties/{propertyId}/buildings",
            "/api/v1/properties/{propertyId}/buildings/{buildingId}/floors",
        })
        {
            paths.GetProperty(path).TryGetProperty("post", out _).ShouldBeTrue();
            paths.GetProperty(path).TryGetProperty("get", out _).ShouldBeTrue();
            var idName = path.EndsWith("/floors", StringComparison.Ordinal) ? "floorId" : "buildingId";
            var detail = path + "/{" + idName + "}";
            paths.GetProperty(detail).TryGetProperty("put", out _).ShouldBeTrue();
            paths.GetProperty(detail).TryGetProperty("delete", out _).ShouldBeFalse();
            paths.GetProperty(detail + "/deactivate").TryGetProperty("post", out _).ShouldBeTrue();
            paths.GetProperty(detail + "/reactivate").TryGetProperty("post", out _).ShouldBeTrue();
        }
        var schemas = document.RootElement.GetProperty("components").GetProperty("schemas");
        AssertFields(schemas, "CreateBuildingRequest", ["code", "name"]);
        AssertFields(schemas, "UpdateBuildingRequest", ["name", "version"]);
        AssertFields(schemas, "CreateFloorRequest", ["code", "name", "displayOrder"]);
        AssertFields(schemas, "UpdateFloorRequest", ["name", "displayOrder", "version"]);
        AssertFields(schemas, "BuildingLifecycleRequest", ["reason", "version"]);
        AssertFields(schemas, "FloorLifecycleRequest", ["reason", "version"]);
        AssertFields(schemas, "BuildingDto", ["id", "propertyId", "code", "name", "status", "version"]);
        AssertFields(schemas, "FloorDto", ["id", "propertyId", "buildingId", "code", "name", "displayOrder", "status", "version"]);
    }

    private static void AssertFields(JsonElement schemas, string schemaName, string[] fields)
    {
        schemas.GetProperty(schemaName).GetProperty("properties").EnumerateObject()
            .Select(property => property.Name).ShouldBe(fields, ignoreOrder: true);
    }
}
