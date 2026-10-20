using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using AutoMapper;
using BHMS_Backend.Application.Properties.Rooms;
using BHMS_Backend.Domain.Properties;
using BHMS_Backend.Web.Contracts;
using Microsoft.Extensions.DependencyInjection;

namespace BHMS_Backend.Web.FunctionalTests;

public sealed class RoomContractTests
{
    [Test]
    public async Task OpenApiShouldExposeOnlyCreateWithWebOwnedPayloads()
    {
        await using var factory = new ProblemDetailsWebApiFactory();
        using var client = factory.CreateClient();
        var document = JsonNode.Parse(await client.GetStringAsync("/openapi/v1.json"))!;
        var paths = document["paths"]!.AsObject();
        paths
            .Where(path => path.Key.StartsWith("/api/v1/rooms", StringComparison.Ordinal))
            .Select(path => path.Key)
            .ShouldBe(["/api/v1/rooms"]);
        var route = paths["/api/v1/rooms"]!.AsObject();
        route.Select(operation => operation.Key).ShouldBe(["post"]);
        var post = route["post"]!;
        post["requestBody"]!["content"]!["application/json"]!["schema"]!["$ref"]!
            .GetValue<string>()
            .ShouldBe("#/components/schemas/CreateRoomRequest");
        post["responses"]!["201"]!["content"]!["application/json"]!["schema"]!["$ref"]!
            .GetValue<string>()
            .ShouldBe("#/components/schemas/RoomResponse");
        var schemas = document["components"]!["schemas"]!;
        schemas["RoomResponse"]!["properties"]!["version"]!["format"]!
            .GetValue<string>()
            .ShouldBe("uint32");
        schemas["RoomResponse"]!["properties"]!
            .AsObject()
            .Select(field => field.Key)
            .ShouldBe(
                [
                    "id",
                    "propertyId",
                    "buildingId",
                    "floorId",
                    "code",
                    "typeLabel",
                    "area",
                    "currentRentalAmount",
                    "capacity",
                    "status",
                    "version",
                ],
                ignoreOrder: true
            );
        schemas["CreateRoomRequest"]!["required"]!
            .AsArray()
            .Select(field => field!.GetValue<string>())
            .ShouldBe(
                ["propertyId", "code", "typeLabel", "currentRentalAmount", "capacity", "status"],
                ignoreOrder: true
            );
        using var anonymous = await client.PostAsync("/api/v1/rooms", null);
        anonymous.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Test]
    public async Task MappingShouldPreserveVndNullsAndCanonicalState()
    {
        await using var factory = new ProblemDetailsWebApiFactory();
        var mapper = factory.Services.GetRequiredService<IMapper>();
        mapper.ConfigurationProvider.AssertConfigurationIsValid();
        var room = Room.Create(
            Guid.NewGuid(),
            null,
            null,
            "R",
            "Studio",
            null,
            Money.Create(long.MaxValue),
            1,
            RoomStatus.Inactive
        );
        var dto = mapper.Map<RoomDto>(room);
        var result = mapper.Map<RoomResponse>(dto);
        result.ShouldBe(
            new RoomResponse(
                room.Id,
                room.PropertyId,
                null,
                null,
                "R",
                "Studio",
                null,
                long.MaxValue,
                1,
                "inactive",
                0
            )
        );
        var json = JsonSerializer.SerializeToElement(
            result,
            new JsonSerializerOptions(JsonSerializerDefaults.Web)
        );
        json.GetProperty("currentRentalAmount").GetInt64().ShouldBe(long.MaxValue);
        json.GetProperty("area").ValueKind.ShouldBe(JsonValueKind.Null);
    }
}
