using AutoMapper;
using BHMS_Backend.Application.Common.Pagination;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Properties.Hierarchy.Floors.Commands.CreateFloor;
using BHMS_Backend.Application.Properties.Hierarchy.Floors.Commands.SetFloorStatus;
using BHMS_Backend.Application.Properties.Hierarchy.Floors.Commands.UpdateFloor;
using BHMS_Backend.Application.Properties.Hierarchy.Floors.Queries.GetFloor;
using BHMS_Backend.Application.Properties.Hierarchy.Floors.Queries.GetFloors;
using BHMS_Backend.Web.Contracts;
using BHMS_Backend.Web.Infrastructure;
using Microsoft.AspNetCore.Mvc;

namespace BHMS_Backend.Web.Endpoints;

public sealed class Floors : IEndpointGroup
{
    public static string? RoutePrefix =>
        "/api/v1/properties/{propertyId:guid}/buildings/{buildingId:guid}/floors";

    public static void Map(RouteGroupBuilder groupBuilder)
    {
        groupBuilder
            .MapPost(CreateFloor)
            .Produces<FloorResponse>(StatusCodes.Status201Created)
            .RequireAuthorization()
            .WithIdempotency(Capabilities.PropertyManage, propertyScoped: true);
        groupBuilder
            .MapGet(ListFloors)
            .Produces<PageResponse<FloorResponse>>(StatusCodes.Status200OK)
            .RequireAuthorization();
        groupBuilder
            .MapGet(GetFloor, "/{floorId:guid}")
            .Produces<FloorResponse>(StatusCodes.Status200OK)
            .RequireAuthorization();
        groupBuilder
            .MapPut(UpdateFloor, "/{floorId:guid}")
            .Produces<FloorResponse>(StatusCodes.Status200OK)
            .RequireAuthorization();
        groupBuilder
            .MapPost(DeactivateFloor, "/{floorId:guid}/deactivate")
            .Produces<FloorResponse>(StatusCodes.Status200OK)
            .RequireAuthorization();
        groupBuilder
            .MapPost(ReactivateFloor, "/{floorId:guid}/reactivate")
            .Produces<FloorResponse>(StatusCodes.Status200OK)
            .RequireAuthorization();
    }

    [EndpointSummary("Create Floor")]
    public static async Task<IResult> CreateFloor(
        Guid propertyId,
        Guid buildingId,
        [FromBody] CreateFloorRequest request,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new CreateFloorCommand(
                propertyId,
                buildingId,
                request.Code,
                request.Name,
                request.DisplayOrder
            ),
            cancellationToken
        );
        if (result.IsFailure)
        {
            return result.Error.ToHttpResult();
        }
        return TypedResults.Created(
            $"/api/v1/properties/{propertyId:D}/buildings/{buildingId:D}/floors/{result.Value.Id:D}",
            mapper.Map<FloorResponse>(result.Value)
        );
    }

    [EndpointSummary("List Floors")]
    public static async Task<IResult> ListFloors(
        Guid propertyId,
        Guid buildingId,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken,
        [FromQuery] string? search = null,
        [FromQuery] string? status = null,
        [FromQuery] int page = PaginationDefaults.Page,
        [FromQuery] int pageSize = PaginationDefaults.PageSize
    )
    {
        var result = await sender.Send(
            new GetFloorsQuery(propertyId, buildingId, search, status)
            {
                Page = page,
                PageSize = pageSize,
            },
            cancellationToken
        );
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Ok(mapper.Map<PageResponse<FloorResponse>>(result.Value));
    }

    [EndpointSummary("Get Floor")]
    public static async Task<IResult> GetFloor(
        Guid propertyId,
        Guid buildingId,
        Guid floorId,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new GetFloorQuery(propertyId, buildingId, floorId),
            cancellationToken
        );
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Ok(mapper.Map<FloorResponse>(result.Value));
    }

    [EndpointSummary("Update Floor")]
    public static async Task<IResult> UpdateFloor(
        Guid propertyId,
        Guid buildingId,
        Guid floorId,
        [FromBody] UpdateFloorRequest request,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new UpdateFloorCommand(
                propertyId,
                buildingId,
                floorId,
                request.Name,
                request.DisplayOrder,
                request.Version
            ),
            cancellationToken
        );
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Ok(mapper.Map<FloorResponse>(result.Value));
    }

    [EndpointSummary("Deactivate Floor")]
    public static async Task<IResult> DeactivateFloor(
        Guid propertyId,
        Guid buildingId,
        Guid floorId,
        [FromBody] FloorLifecycleRequest request,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new SetFloorStatusCommand(
                propertyId,
                buildingId,
                floorId,
                false,
                request.Reason,
                request.Version
            ),
            cancellationToken
        );
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Ok(mapper.Map<FloorResponse>(result.Value));
    }

    [EndpointSummary("Reactivate Floor")]
    public static async Task<IResult> ReactivateFloor(
        Guid propertyId,
        Guid buildingId,
        Guid floorId,
        [FromBody] FloorLifecycleRequest request,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new SetFloorStatusCommand(
                propertyId,
                buildingId,
                floorId,
                true,
                request.Reason,
                request.Version
            ),
            cancellationToken
        );
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Ok(mapper.Map<FloorResponse>(result.Value));
    }
}
