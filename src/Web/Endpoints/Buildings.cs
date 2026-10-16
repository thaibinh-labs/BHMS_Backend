using BHMS_Backend.Application.Common.Pagination;
using BHMS_Backend.Application.Properties.Hierarchy;
using BHMS_Backend.Application.Properties.Hierarchy.Buildings;
using BHMS_Backend.Application.Properties.Hierarchy.Buildings.Commands.CreateBuilding;
using BHMS_Backend.Application.Properties.Hierarchy.Buildings.Commands.UpdateBuilding;
using BHMS_Backend.Application.Properties.Hierarchy.Buildings.Commands.SetBuildingStatus;
using BHMS_Backend.Application.Properties.Hierarchy.Buildings.Queries.GetBuilding;
using BHMS_Backend.Application.Properties.Hierarchy.Buildings.Queries.GetBuildings;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace BHMS_Backend.Web.Endpoints;

public sealed class Buildings : IEndpointGroup
{
    public static string? RoutePrefix => "/api/v1/properties/{propertyId:guid}/buildings";

    public static void Map(RouteGroupBuilder groupBuilder)
    {
        groupBuilder.MapPost(CreateBuilding).RequireAuthorization();
        groupBuilder.MapGet(ListBuildings).RequireAuthorization();
        groupBuilder.MapGet(GetBuilding, "/{buildingId:guid}").RequireAuthorization();
        groupBuilder.MapPut(UpdateBuilding, "/{buildingId:guid}").RequireAuthorization();
        groupBuilder.MapPost(DeactivateBuilding, "/{buildingId:guid}/deactivate").RequireAuthorization();
        groupBuilder.MapPost(ReactivateBuilding, "/{buildingId:guid}/reactivate").RequireAuthorization();
    }

    [EndpointSummary("Create Building")]
    public static async Task<Created<BuildingDto>> CreateBuilding(
        Guid propertyId, [FromBody] CreateBuildingRequest request, ISender sender, CancellationToken cancellationToken)
    {
        var result = await sender.Send(new CreateBuildingCommand(propertyId, request.Code, request.Name), cancellationToken);
        return TypedResults.Created($"/api/v1/properties/{propertyId:D}/buildings/{result.Id:D}", result);
    }

    [EndpointSummary("List Buildings")]
    public static Task<PagedResult<BuildingDto>> ListBuildings(
        Guid propertyId, ISender sender, CancellationToken cancellationToken,
        [FromQuery] string? search = null, [FromQuery] string? status = null,
        [FromQuery] int page = PaginationDefaults.Page, [FromQuery] int pageSize = PaginationDefaults.PageSize)
    {
        return sender.Send(new GetBuildingsQuery(propertyId, search, status)
        {
            Page = page,
            PageSize = pageSize,
        }, cancellationToken);
    }

    [EndpointSummary("Get Building")]
    public static Task<BuildingDto> GetBuilding(Guid propertyId, Guid buildingId, ISender sender, CancellationToken cancellationToken)
    {
        return sender.Send(new GetBuildingQuery(propertyId, buildingId), cancellationToken);
    }

    [EndpointSummary("Update Building")]
    public static Task<BuildingDto> UpdateBuilding(
        Guid propertyId, Guid buildingId, [FromBody] UpdateBuildingRequest request,
        ISender sender, CancellationToken cancellationToken)
    {
        return sender.Send(new UpdateBuildingCommand(propertyId, buildingId, request.Name, request.Version), cancellationToken);
    }

    [EndpointSummary("Deactivate Building")]
    public static Task<BuildingDto> DeactivateBuilding(
        Guid propertyId, Guid buildingId, [FromBody] BuildingLifecycleRequest request,
        ISender sender, CancellationToken cancellationToken)
    {
        return sender.Send(new SetBuildingStatusCommand(propertyId, buildingId, false, request.Reason, request.Version), cancellationToken);
    }

    [EndpointSummary("Reactivate Building")]
    public static Task<BuildingDto> ReactivateBuilding(
        Guid propertyId, Guid buildingId, [FromBody] BuildingLifecycleRequest request,
        ISender sender, CancellationToken cancellationToken)
    {
        return sender.Send(new SetBuildingStatusCommand(propertyId, buildingId, true, request.Reason, request.Version), cancellationToken);
    }
}

public sealed record CreateBuildingRequest(string Code, string Name);
public sealed record UpdateBuildingRequest(string Name, uint Version);
public sealed record BuildingLifecycleRequest(string Reason, uint Version);
