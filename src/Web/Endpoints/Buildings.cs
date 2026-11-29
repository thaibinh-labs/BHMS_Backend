using AutoMapper;
using BHMS_Backend.Application.Common.Pagination;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Properties.Hierarchy.Buildings.Commands.CreateBuilding;
using BHMS_Backend.Application.Properties.Hierarchy.Buildings.Commands.SetBuildingStatus;
using BHMS_Backend.Application.Properties.Hierarchy.Buildings.Commands.UpdateBuilding;
using BHMS_Backend.Application.Properties.Hierarchy.Buildings.Queries.GetBuilding;
using BHMS_Backend.Application.Properties.Hierarchy.Buildings.Queries.GetBuildings;
using BHMS_Backend.Web.Contracts;
using Microsoft.AspNetCore.Mvc;

namespace BHMS_Backend.Web.Endpoints;

public sealed class Buildings : IEndpointGroup
{
    public static string? RoutePrefix => "/api/v1/properties/{propertyId:guid}/buildings";

    public static void Map(RouteGroupBuilder groupBuilder)
    {
        groupBuilder
            .MapPost(CreateBuilding)
            .Produces<BuildingResponse>(StatusCodes.Status201Created)
            .WithIdempotency(Capabilities.PropertyManage, propertyScoped: true);
        groupBuilder
            .MapGet(ListBuildings)
            .Produces<PageResponse<BuildingResponse>>(StatusCodes.Status200OK);
        groupBuilder
            .MapGet(GetBuilding, "/{buildingId:guid}")
            .Produces<BuildingResponse>(StatusCodes.Status200OK);
        groupBuilder
            .MapPut(UpdateBuilding, "/{buildingId:guid}")
            .Produces<BuildingResponse>(StatusCodes.Status200OK);
        groupBuilder
            .MapPut(SetBuildingStatus, "/{buildingId:guid}/status")
            .Produces<BuildingResponse>(StatusCodes.Status200OK);
    }

    [EndpointSummary("Create Building")]
    public static async Task<IResult> CreateBuilding(
        Guid propertyId,
        [FromBody] CreateBuildingRequest request,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new CreateBuildingCommand(propertyId, request.Code, request.Name),
            cancellationToken
        );
        if (result.IsFailure)
        {
            return result.Error.ToHttpResult();
        }
        return TypedResults.Created(
            $"/api/v1/properties/{propertyId:D}/buildings/{result.Value.Id:D}",
            mapper.Map<BuildingResponse>(result.Value)
        );
    }

    [EndpointSummary("List Buildings")]
    public static async Task<IResult> ListBuildings(
        Guid propertyId,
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
            new GetBuildingsQuery(propertyId, search, status) { Page = page, PageSize = pageSize },
            cancellationToken
        );
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Ok(mapper.Map<PageResponse<BuildingResponse>>(result.Value));
    }

    [EndpointSummary("Get Building")]
    public static async Task<IResult> GetBuilding(
        Guid propertyId,
        Guid buildingId,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new GetBuildingQuery(propertyId, buildingId),
            cancellationToken
        );
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Ok(mapper.Map<BuildingResponse>(result.Value));
    }

    [EndpointSummary("Update Building")]
    public static async Task<IResult> UpdateBuilding(
        Guid propertyId,
        Guid buildingId,
        [FromBody] UpdateBuildingRequest request,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new UpdateBuildingCommand(propertyId, buildingId, request.Name, request.Version),
            cancellationToken
        );
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Ok(mapper.Map<BuildingResponse>(result.Value));
    }

    [EndpointSummary("Set Building status")]
    [EndpointDescription(
        "Sets a Building of the selected Property active or inactive with the required reason and the current version. Requires contextual property.manage. Deactivation needs its Floors and Rooms inactive; activation needs an active Property. A Building already in the requested state is returned unchanged and records no audit. Blocked changes return 409 lifecycle_conflict; a stale version returns 409 concurrency_conflict."
    )]
    public static async Task<IResult> SetBuildingStatus(
        Guid propertyId,
        Guid buildingId,
        [FromBody] BuildingStatusRequest request,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new SetBuildingStatusCommand(
                propertyId,
                buildingId,
                request.IsActive,
                request.Reason,
                request.Version
            ),
            cancellationToken
        );
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Ok(mapper.Map<BuildingResponse>(result.Value));
    }
}
