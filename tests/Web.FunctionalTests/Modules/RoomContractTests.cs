using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using AutoMapper;
using BHMS_Backend.Application.Properties.Rooms;
using BHMS_Backend.Domain.Properties;
using BHMS_Backend.Web.Contracts;
using Microsoft.Extensions.DependencyInjection;

namespace BHMS_Backend.Web.FunctionalTests.Modules;

public sealed class RoomContractTests
{
    [Test]
    public async Task OpenApiShouldExposeRoomRoutesWithWebOwnedPayloads()
    {
        await using var factory = new ProblemDetailsWebApiFactory();
        using var client = factory.CreateClient();
        var document = JsonNode.Parse(await client.GetStringAsync("/openapi/v1.json"))!;
        var paths = document["paths"]!.AsObject();
        paths
            .Select(pair => pair.Key)
            .Where(path =>
                path.StartsWith("/api/v1/rooms", StringComparison.Ordinal)
                || path.StartsWith(
                    "/api/v1/properties/{propertyId}/rooms",
                    StringComparison.Ordinal
                )
            )
            .ShouldBe(
                [
                    "/api/v1/properties/{propertyId}/rooms",
                    "/api/v1/properties/{propertyId}/rooms/{roomId}",
                    "/api/v1/properties/{propertyId}/rooms/{roomId}/deactivate",
                    "/api/v1/properties/{propertyId}/rooms/{roomId}/reactivate",
                ],
                ignoreOrder: true
            );
        paths.ContainsKey("/api/v1/rooms").ShouldBeFalse();
        var nestedParameters = paths["/api/v1/properties/{propertyId}/rooms"]!["get"]![
            "parameters"
        ]!.AsArray();
        nestedParameters
            .Count(parameter => parameter!["name"]!.GetValue<string>() == "propertyId")
            .ShouldBe(1);
        nestedParameters.Single(parameter =>
            parameter!["name"]!.GetValue<string>() == "propertyId"
        )!["in"]!
            .GetValue<string>()
            .ShouldBe("path");
        var route = paths["/api/v1/properties/{propertyId}/rooms"]!.AsObject();
        route.Select(operation => operation.Key).ShouldBe(["post", "get"], ignoreOrder: true);
        var post = route["post"]!;
        var independentOnly = route["get"]!["parameters"]!
            .AsArray()
            .Single(parameter => parameter!["name"]!.GetValue<string>() == "independentOnly")!;
        independentOnly["in"]!.GetValue<string>().ShouldBe("query");
        independentOnly["required"]?.GetValue<bool>().ShouldNotBe(true);
        independentOnly["schema"]!["type"]!.GetValue<string>().ShouldBe("boolean");
        independentOnly["schema"]!["default"]!.GetValue<bool>().ShouldBeFalse();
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
                ["code", "typeLabel", "currentRentalAmount", "capacity", "status"],
                ignoreOrder: true
            );
        schemas["CreateRoomRequest"]!["properties"]!
            .AsObject()
            .ContainsKey("propertyId")
            .ShouldBeFalse();
        schemas["UpdateRoomRequest"]!["properties"]!
            .AsObject()
            .Select(field => field.Key)
            .ShouldBe(
                [
                    "typeLabel",
                    "area",
                    "currentRentalAmount",
                    "capacity",
                    "buildingId",
                    "floorId",
                    "version",
                ],
                ignoreOrder: true
            );
        schemas["RoomLifecycleRequest"]!["properties"]!
            .AsObject()
            .Select(field => field.Key)
            .ShouldBe(["reason", "version"], ignoreOrder: true);
        paths["/api/v1/properties/{propertyId}/rooms/{roomId}"]!
            .AsObject()
            .Select(pair => pair.Key)
            .ShouldBe(["get", "put"], ignoreOrder: true);
        schemas["RoomReadResponse"]!["properties"]!
            .AsObject()
            .ContainsKey("currentOccupantCount")
            .ShouldBeTrue();
        using var anonymous = await client.PostAsync(
            $"/api/v1/properties/{Guid.NewGuid()}/rooms",
            null
        );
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
