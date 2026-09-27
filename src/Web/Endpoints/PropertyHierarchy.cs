using BHMS_Backend.Application.Properties;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace BHMS_Backend.Web.Endpoints;

public sealed class PropertyHierarchy : IEndpointGroup
{
    public static string? RoutePrefix => "/api/v1/properties/{propertyId:guid}";
    public static void Map(RouteGroupBuilder group)
    {
        group.MapGet("/buildings", ListBuildings).RequireAuthorization();
        group.MapGet("/buildings/{id:guid}", GetBuilding).RequireAuthorization();
        group.MapPost("/buildings", CreateBuilding).RequireAuthorization();
        group.MapPut("/buildings/{id:guid}", UpdateBuilding).RequireAuthorization();
        group.MapPost("/buildings/{id:guid}/deactivate", DeactivateBuilding).RequireAuthorization();
        group.MapPost("/buildings/{id:guid}/reactivate", ReactivateBuilding).RequireAuthorization();
        group.MapGet("/buildings/{buildingId:guid}/floors", ListFloors).RequireAuthorization();
        group.MapGet("/buildings/{buildingId:guid}/floors/{id:guid}", GetFloor).RequireAuthorization();
        group.MapPost("/buildings/{buildingId:guid}/floors", CreateFloor).RequireAuthorization();
        group.MapPut("/buildings/{buildingId:guid}/floors/{id:guid}", UpdateFloor).RequireAuthorization();
        group.MapPost("/buildings/{buildingId:guid}/floors/{id:guid}/deactivate", DeactivateFloor).RequireAuthorization();
        group.MapPost("/buildings/{buildingId:guid}/floors/{id:guid}/reactivate", ReactivateFloor).RequireAuthorization();
    }
    private static async Task<Ok<HierarchyDto>> GetBuilding(Guid propertyId,Guid id,HierarchyCommandService s,CancellationToken c)=>TypedResults.Ok(await s.GetBuilding(propertyId,id,c));
    private static async Task<Ok<IReadOnlyList<HierarchyDto>>> ListBuildings(Guid propertyId,HierarchyCommandService s,CancellationToken c)=>TypedResults.Ok(await s.ListBuildings(propertyId,c));
    private static async Task<Ok<HierarchyDto>> GetFloor(Guid propertyId,Guid buildingId,Guid id,HierarchyCommandService s,CancellationToken c)=>TypedResults.Ok(await s.GetFloor(propertyId,buildingId,id,c));
    private static async Task<Ok<IReadOnlyList<HierarchyDto>>> ListFloors(Guid propertyId,Guid buildingId,HierarchyCommandService s,CancellationToken c)=>TypedResults.Ok(await s.ListFloors(propertyId,buildingId,c));
    private static async Task<Created<HierarchyDto>> CreateBuilding(Guid propertyId,[FromBody]HierarchyCreateRequest r,ISender sender,CancellationToken c){var x=await sender.Send(new CreateBuildingCommand(propertyId,r.Code,r.Name),c);return TypedResults.Created($"/api/v1/properties/{propertyId:D}/buildings/{x.Id:D}",x);}
    private static async Task<Created<HierarchyDto>> CreateFloor(Guid propertyId,Guid buildingId,[FromBody]HierarchyCreateRequest r,ISender sender,CancellationToken c){var x=await sender.Send(new CreateFloorCommand(propertyId,buildingId,r.Code,r.Name),c);return TypedResults.Created($"/api/v1/properties/{propertyId:D}/buildings/{buildingId:D}/floors/{x.Id:D}",x);}
    private static async Task<Ok<HierarchyDto>> UpdateBuilding(Guid propertyId,Guid id,[FromBody]HierarchyUpdateRequest r,ISender sender,CancellationToken c)=>TypedResults.Ok(await sender.Send(new UpdateBuildingCommand(propertyId,id,r.Name,r.Version),c));
    private static async Task<Ok<HierarchyDto>> UpdateFloor(Guid propertyId,Guid buildingId,Guid id,[FromBody]HierarchyUpdateRequest r,ISender sender,CancellationToken c)=>TypedResults.Ok(await sender.Send(new UpdateFloorCommand(propertyId,buildingId,id,r.Name,r.Version),c));
    private static async Task<Ok<HierarchyDto>> DeactivateBuilding(Guid propertyId,Guid id,[FromBody]HierarchyLifecycleRequest r,ISender sender,CancellationToken c)=>TypedResults.Ok(await sender.Send(new BuildingLifecycleCommand(propertyId,id,r.Version,r.Reason,false),c));
    private static async Task<Ok<HierarchyDto>> ReactivateBuilding(Guid propertyId,Guid id,[FromBody]HierarchyLifecycleRequest r,ISender sender,CancellationToken c)=>TypedResults.Ok(await sender.Send(new BuildingLifecycleCommand(propertyId,id,r.Version,r.Reason,true),c));
    private static async Task<Ok<HierarchyDto>> DeactivateFloor(Guid propertyId,Guid buildingId,Guid id,[FromBody]HierarchyLifecycleRequest r,ISender sender,CancellationToken c)=>TypedResults.Ok(await sender.Send(new FloorLifecycleCommand(propertyId,buildingId,id,r.Version,r.Reason,false),c));
    private static async Task<Ok<HierarchyDto>> ReactivateFloor(Guid propertyId,Guid buildingId,Guid id,[FromBody]HierarchyLifecycleRequest r,ISender sender,CancellationToken c)=>TypedResults.Ok(await sender.Send(new FloorLifecycleCommand(propertyId,buildingId,id,r.Version,r.Reason,true),c));
}
public sealed record HierarchyCreateRequest(string Code,string Name);
public sealed record HierarchyUpdateRequest(string Name,uint Version);
public sealed record HierarchyLifecycleRequest(uint Version,string Reason);
