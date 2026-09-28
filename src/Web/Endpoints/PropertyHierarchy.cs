using BHMS_Backend.Application.Properties;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace BHMS_Backend.Web.Endpoints;

public sealed class PropertyHierarchy : IEndpointGroup
{
    public static string? RoutePrefix => "/api/v1/properties/{propertyId:guid}";
    public static void Map(RouteGroupBuilder group)
    {
        group.MapGet("/buildings", ListBuildings)
            .RequireAuthorization();
        group.MapGet("/buildings/{id:guid}", GetBuilding)
            .RequireAuthorization();
        group.MapPost("/buildings", CreateBuilding)
            .RequireAuthorization();
        group.MapPut("/buildings/{id:guid}", UpdateBuilding)
            .RequireAuthorization();
        group.MapPost("/buildings/{id:guid}/deactivate", DeactivateBuilding)
            .RequireAuthorization();
        group.MapPost("/buildings/{id:guid}/reactivate", ReactivateBuilding)
            .RequireAuthorization();
        group.MapGet("/buildings/{buildingId:guid}/floors", ListFloors)
            .RequireAuthorization();
        group.MapGet("/buildings/{buildingId:guid}/floors/{id:guid}", GetFloor)
            .RequireAuthorization();
        group.MapPost("/buildings/{buildingId:guid}/floors", CreateFloor)
            .RequireAuthorization();
        group.MapPut("/buildings/{buildingId:guid}/floors/{id:guid}", UpdateFloor)
            .RequireAuthorization();
        group.MapPost("/buildings/{buildingId:guid}/floors/{id:guid}/deactivate", DeactivateFloor)
            .RequireAuthorization();
        group.MapPost("/buildings/{buildingId:guid}/floors/{id:guid}/reactivate", ReactivateFloor)
            .RequireAuthorization();
    }
    private static async Task<Ok<HierarchyDto>> GetBuilding(
        Guid propertyId,
        Guid id,
        HierarchyCommandService service,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.GetBuilding(propertyId, id, cancellationToken));

    private static async Task<Ok<IReadOnlyList<HierarchyDto>>> ListBuildings(
        Guid propertyId,
        HierarchyCommandService service,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.ListBuildings(propertyId, cancellationToken));

    private static async Task<Ok<HierarchyDto>> GetFloor(
        Guid propertyId,
        Guid buildingId,
        Guid id,
        HierarchyCommandService service,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.GetFloor(propertyId, buildingId, id, cancellationToken));

    private static async Task<Ok<IReadOnlyList<HierarchyDto>>> ListFloors(
        Guid propertyId,
        Guid buildingId,
        HierarchyCommandService service,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.ListFloors(propertyId, buildingId, cancellationToken));

    private static async Task<Created<HierarchyDto>> CreateBuilding(
        Guid propertyId,
        [FromBody] HierarchyCreateRequest request,
        ISender sender,
        CancellationToken cancellationToken)
    {
        var building = await sender.Send(
            new CreateBuildingCommand(propertyId, request.Code, request.Name),
            cancellationToken);
        return TypedResults.Created($"/api/v1/properties/{propertyId:D}/buildings/{building.Id:D}", building);
    }

    private static async Task<Created<HierarchyDto>> CreateFloor(
        Guid propertyId,
        Guid buildingId,
        [FromBody] HierarchyCreateRequest request,
        ISender sender,
        CancellationToken cancellationToken)
    {
        var floor = await sender.Send(
            new CreateFloorCommand(propertyId, buildingId, request.Code, request.Name),
            cancellationToken);
        return TypedResults.Created(
            $"/api/v1/properties/{propertyId:D}/buildings/{buildingId:D}/floors/{floor.Id:D}",
            floor);
    }
    private static async Task<Ok<HierarchyDto>> UpdateBuilding(
        Guid propertyId,
        Guid id,
        [FromBody] HierarchyUpdateRequest request,
        ISender sender,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await sender.Send(
            new UpdateBuildingCommand(propertyId, id, request.Name, request.Version),
            cancellationToken));

    private static async Task<Ok<HierarchyDto>> UpdateFloor(
        Guid propertyId,
        Guid buildingId,
        Guid id,
        [FromBody] HierarchyUpdateRequest request,
        ISender sender,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await sender.Send(
            new UpdateFloorCommand(propertyId, buildingId, id, request.Name, request.Version),
            cancellationToken));

    private static async Task<Ok<HierarchyDto>> DeactivateBuilding(
        Guid propertyId,
        Guid id,
        [FromBody] HierarchyLifecycleRequest request,
        ISender sender,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await sender.Send(
            new BuildingLifecycleCommand(propertyId, id, request.Version, request.Reason, false),
            cancellationToken));

    private static async Task<Ok<HierarchyDto>> ReactivateBuilding(
        Guid propertyId,
        Guid id,
        [FromBody] HierarchyLifecycleRequest request,
        ISender sender,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await sender.Send(
            new BuildingLifecycleCommand(propertyId, id, request.Version, request.Reason, true),
            cancellationToken));

    private static async Task<Ok<HierarchyDto>> DeactivateFloor(
        Guid propertyId,
        Guid buildingId,
        Guid id,
        [FromBody] HierarchyLifecycleRequest request,
        ISender sender,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await sender.Send(
            new FloorLifecycleCommand(propertyId, buildingId, id, request.Version, request.Reason, false),
            cancellationToken));

    private static async Task<Ok<HierarchyDto>> ReactivateFloor(
        Guid propertyId,
        Guid buildingId,
        Guid id,
        [FromBody] HierarchyLifecycleRequest request,
        ISender sender,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await sender.Send(
            new FloorLifecycleCommand(propertyId, buildingId, id, request.Version, request.Reason, true),
            cancellationToken));
}
public sealed record HierarchyCreateRequest(string Code, string Name);
public sealed record HierarchyUpdateRequest(string Name, uint Version);
public sealed record HierarchyLifecycleRequest(uint Version, string Reason);
