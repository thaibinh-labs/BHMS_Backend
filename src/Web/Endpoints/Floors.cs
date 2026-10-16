using BHMS_Backend.Application.Common.Pagination;
using BHMS_Backend.Application.Properties.Hierarchy;
using BHMS_Backend.Application.Properties.Hierarchy.Floors;
using BHMS_Backend.Application.Properties.Hierarchy.Floors.Commands.CreateFloor;
using BHMS_Backend.Application.Properties.Hierarchy.Floors.Commands.UpdateFloor;
using BHMS_Backend.Application.Properties.Hierarchy.Floors.Commands.SetFloorStatus;
using BHMS_Backend.Application.Properties.Hierarchy.Floors.Queries.GetFloor;
using BHMS_Backend.Application.Properties.Hierarchy.Floors.Queries.GetFloors;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace BHMS_Backend.Web.Endpoints;

public sealed class Floors : IEndpointGroup
{
    public static string? RoutePrefix => "/api/v1/properties/{propertyId:guid}/buildings/{buildingId:guid}/floors";

    public static void Map(RouteGroupBuilder groupBuilder)
    {
        groupBuilder.MapPost(CreateFloor).RequireAuthorization();
        groupBuilder.MapGet(ListFloors).RequireAuthorization();
        groupBuilder.MapGet(GetFloor, "/{floorId:guid}").RequireAuthorization();
        groupBuilder.MapPut(UpdateFloor, "/{floorId:guid}").RequireAuthorization();
        groupBuilder.MapPost(DeactivateFloor, "/{floorId:guid}/deactivate").RequireAuthorization();
        groupBuilder.MapPost(ReactivateFloor, "/{floorId:guid}/reactivate").RequireAuthorization();
    }

    [EndpointSummary("Create Floor")]
    public static async Task<Created<FloorDto>> CreateFloor(
        Guid propertyId, Guid buildingId, [FromBody] CreateFloorRequest request, ISender sender, CancellationToken cancellationToken)
    {
        var result = await sender.Send(new CreateFloorCommand(propertyId, buildingId,
            request.Code, request.Name, request.DisplayOrder), cancellationToken);
        return TypedResults.Created($"/api/v1/properties/{propertyId:D}/buildings/{buildingId:D}/floors/{result.Id:D}", result);
    }

    [EndpointSummary("List Floors")]
    public static Task<PagedResult<FloorDto>> ListFloors(
        Guid propertyId, Guid buildingId, ISender sender, CancellationToken cancellationToken,
        [FromQuery] string? search = null, [FromQuery] string? status = null,
        [FromQuery] int page = PaginationDefaults.Page, [FromQuery] int pageSize = PaginationDefaults.PageSize)
    {
        return sender.Send(new GetFloorsQuery(propertyId, buildingId, search, status)
        {
            Page = page,
            PageSize = pageSize,
        }, cancellationToken);
    }

    [EndpointSummary("Get Floor")]
    public static Task<FloorDto> GetFloor(
        Guid propertyId, Guid buildingId, Guid floorId, ISender sender, CancellationToken cancellationToken)
    {
        return sender.Send(new GetFloorQuery(propertyId, buildingId, floorId), cancellationToken);
    }

    [EndpointSummary("Update Floor")]
    public static Task<FloorDto> UpdateFloor(
        Guid propertyId, Guid buildingId, Guid floorId, [FromBody] UpdateFloorRequest request,
        ISender sender, CancellationToken cancellationToken)
    {
        return sender.Send(new UpdateFloorCommand(propertyId, buildingId, floorId,
            request.Name, request.DisplayOrder, request.Version), cancellationToken);
    }

    [EndpointSummary("Deactivate Floor")]
    public static Task<FloorDto> DeactivateFloor(
        Guid propertyId, Guid buildingId, Guid floorId, [FromBody] FloorLifecycleRequest request,
        ISender sender, CancellationToken cancellationToken)
    {
        return sender.Send(new SetFloorStatusCommand(propertyId, buildingId, floorId,
            false, request.Reason, request.Version), cancellationToken);
    }

    [EndpointSummary("Reactivate Floor")]
    public static Task<FloorDto> ReactivateFloor(
        Guid propertyId, Guid buildingId, Guid floorId, [FromBody] FloorLifecycleRequest request,
        ISender sender, CancellationToken cancellationToken)
    {
        return sender.Send(new SetFloorStatusCommand(propertyId, buildingId, floorId,
            true, request.Reason, request.Version), cancellationToken);
    }
}

public sealed record CreateFloorRequest(string Code, string Name, int? DisplayOrder);
public sealed record UpdateFloorRequest(string Name, int? DisplayOrder, uint Version);
public sealed record FloorLifecycleRequest(string Reason, uint Version);
