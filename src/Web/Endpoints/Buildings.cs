using AutoMapper;
using BHMS_Backend.Application.Common.Pagination;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Properties.Hierarchy.Buildings.Commands.CreateBuilding;
using BHMS_Backend.Application.Properties.Hierarchy.Buildings.Commands.SetBuildingStatus;
using BHMS_Backend.Application.Properties.Hierarchy.Buildings.Commands.UpdateBuilding;
using BHMS_Backend.Application.Properties.Hierarchy.Buildings.Queries.GetBuilding;
using BHMS_Backend.Application.Properties.Hierarchy.Buildings.Queries.GetBuildings;
using BHMS_Backend.Web.Contracts;
using BHMS_Backend.Web.Infrastructure;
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
            .RequireAuthorization()
            .WithIdempotency(Capabilities.PropertyManage, propertyScoped: true);
        groupBuilder
            .MapGet(ListBuildings)
            .Produces<PageResponse<BuildingResponse>>(StatusCodes.Status200OK)
            .RequireAuthorization();
        groupBuilder
            .MapGet(GetBuilding, "/{buildingId:guid}")
            .Produces<BuildingResponse>(StatusCodes.Status200OK)
            .RequireAuthorization();
        groupBuilder
            .MapPut(UpdateBuilding, "/{buildingId:guid}")
            .Produces<BuildingResponse>(StatusCodes.Status200OK)
            .RequireAuthorization();
        groupBuilder
            .MapPost(DeactivateBuilding, "/{buildingId:guid}/deactivate")
            .Produces<BuildingResponse>(StatusCodes.Status200OK)
            .RequireAuthorization();
        groupBuilder
            .MapPost(ReactivateBuilding, "/{buildingId:guid}/reactivate")
            .Produces<BuildingResponse>(StatusCodes.Status200OK)
            .RequireAuthorization();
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

    [EndpointSummary("Deactivate Building")]
    public static async Task<IResult> DeactivateBuilding(
        Guid propertyId,
        Guid buildingId,
        [FromBody] BuildingLifecycleRequest request,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new SetBuildingStatusCommand(
                propertyId,
                buildingId,
                false,
                request.Reason,
                request.Version
            ),
            cancellationToken
        );
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Ok(mapper.Map<BuildingResponse>(result.Value));
    }

    [EndpointSummary("Reactivate Building")]
    public static async Task<IResult> ReactivateBuilding(
        Guid propertyId,
        Guid buildingId,
        [FromBody] BuildingLifecycleRequest request,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new SetBuildingStatusCommand(
                propertyId,
                buildingId,
                true,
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
