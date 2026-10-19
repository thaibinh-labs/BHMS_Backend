using System.Text.Json.Nodes;
using AutoMapper;
using BHMS_Backend.Application.Common.Pagination;
using BHMS_Backend.Application.Properties;
using BHMS_Backend.Application.Properties.Hierarchy.Buildings;
using BHMS_Backend.Application.Properties.Hierarchy.Floors;
using BHMS_Backend.Web.Contracts;
using Microsoft.Extensions.DependencyInjection;

namespace BHMS_Backend.Web.FunctionalTests;

public sealed class PropertyResponseContractTests
{
    [TestCase(
        "/api/v1/properties",
        "PropertyResponse",
        "PageResponseOfPropertySummaryResponse",
        "PropertySummaryResponse"
    )]
    [TestCase(
        "/api/v1/properties/{propertyId}/buildings",
        "BuildingResponse",
        "PageResponseOfBuildingResponse",
        "BuildingResponse"
    )]
    [TestCase(
        "/api/v1/properties/{propertyId}/buildings/{buildingId}/floors",
        "FloorResponse",
        "PageResponseOfFloorResponse",
        "FloorResponse"
    )]
    public async Task OpenApiShouldExposeWebResponsesAndPagedItems(
        string path,
        string responseSchema,
        string pageSchema,
        string itemSchema
    )
    {
        await using var factory = new ProblemDetailsWebApiFactory();
        using var client = factory.CreateClient();
        var document = JsonNode.Parse(await client.GetStringAsync("/openapi/v1.json"))!;
        var route = document["paths"]![path]!;
        var schemas = document["components"]!["schemas"]!;

        route["post"]!["responses"]!["201"]!["content"]!["application/json"]!["schema"]!["$ref"]!
            .GetValue<string>()
            .ShouldBe($"#/components/schemas/{responseSchema}");
        route["get"]!["responses"]!["200"]!["content"]!["application/json"]!["schema"]!["$ref"]!
            .GetValue<string>()
            .ShouldBe($"#/components/schemas/{pageSchema}");
        var page = schemas[pageSchema]!["properties"]!.AsObject();
        page.Select(pair => pair.Key)
            .ShouldBe(["items", "totalCount", "page", "pageSize"], ignoreOrder: true);
        page["items"]!["items"]!["$ref"]!
            .GetValue<string>()
            .ShouldBe($"#/components/schemas/{itemSchema}");
        foreach (var field in new[] { "totalCount", "page", "pageSize" })
        {
            page[field]!["type"]!
                .AsArray()
                .Select(type => type!.GetValue<string>())
                .ShouldBe(["integer", "string"], ignoreOrder: true);
        }
        schemas[itemSchema]!["properties"]!["version"]!["format"]!
            .GetValue<string>()
            .ShouldBe("uint32");
    }

    [Test]
    public async Task WebMappingsShouldPreserveNullsVersionsParentsAndPageMetadata()
    {
        await using var factory = new ProblemDetailsWebApiFactory();
        var mapper = factory.Services.GetRequiredService<IMapper>();
        var propertyId = Guid.NewGuid();
        var buildingId = Guid.NewGuid();
        var floorId = Guid.NewGuid();
        const uint version = uint.MaxValue;

        mapper
            .Map<PropertyResponse>(
                new PropertyDto(propertyId, "P", "Property", null, null, "active", version)
            )
            .ShouldBe(
                new PropertyResponse(propertyId, "P", "Property", null, null, "active", version)
            );
        mapper
            .Map<PropertyStatusResponse>(
                new PropertyStatusDto(propertyId, "P", "inactive", version)
            )
            .ShouldBe(new PropertyStatusResponse(propertyId, "P", "inactive", version));
        var propertyPage = mapper.Map<PageResponse<PropertySummaryResponse>>(
            new PagedResult<PropertySummaryDto>(
                [new(propertyId, "P", "Property", null, "Description", "active", version)],
                7,
                2,
                3
            )
        );
        propertyPage.Items.ShouldBe([
            new PropertySummaryResponse(
                propertyId,
                "P",
                "Property",
                null,
                "Description",
                "active",
                version
            ),
        ]);
        (propertyPage.TotalCount, propertyPage.Page, propertyPage.PageSize).ShouldBe((7, 2, 3));
        var buildingPage = mapper.Map<PageResponse<BuildingResponse>>(
            new PagedResult<BuildingDto>(
                [new(buildingId, propertyId, "B", "Building", "active", version)],
                8,
                3,
                2
            )
        );
        buildingPage.Items.ShouldBe([
            new BuildingResponse(buildingId, propertyId, "B", "Building", "active", version),
        ]);
        (buildingPage.TotalCount, buildingPage.Page, buildingPage.PageSize).ShouldBe((8, 3, 2));
        var floorPage = mapper.Map<PageResponse<FloorResponse>>(
            new PagedResult<FloorDto>(
                [new(floorId, propertyId, buildingId, "F", "Floor", null, "inactive", version)],
                9,
                4,
                1
            )
        );
        floorPage.Items.ShouldBe([
            new FloorResponse(
                floorId,
                propertyId,
                buildingId,
                "F",
                "Floor",
                null,
                "inactive",
                version
            ),
        ]);
        (floorPage.TotalCount, floorPage.Page, floorPage.PageSize).ShouldBe((9, 4, 1));
    }
}
