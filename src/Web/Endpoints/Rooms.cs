using AutoMapper;
using BHMS_Backend.Application.Common.Pagination;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Properties.Rooms.Commands.CreateRoom;
using BHMS_Backend.Application.Properties.Rooms.Commands.SetRoomStatus;
using BHMS_Backend.Application.Properties.Rooms.Commands.UpdateRoom;
using BHMS_Backend.Application.Properties.Rooms.Queries.GetPropertyRooms;
using BHMS_Backend.Application.Properties.Rooms.Queries.GetRoom;
using BHMS_Backend.Web.Contracts;
using BHMS_Backend.Web.Infrastructure;
using Microsoft.AspNetCore.Mvc;

namespace BHMS_Backend.Web.Endpoints;

public sealed class Rooms : IEndpointGroup
{
    public static string? RoutePrefix => "/api/v1/properties/{propertyId:guid}/rooms";

    public static void Map(RouteGroupBuilder groupBuilder)
    {
        groupBuilder
            .MapGet(ListPropertyRooms)
            .Produces<PageResponse<RoomReadResponse>>(StatusCodes.Status200OK)
            .RequireAuthorization();
        groupBuilder
            .MapGet(GetRoom, "/{roomId:guid}")
            .Produces<RoomReadResponse>(StatusCodes.Status200OK)
            .RequireAuthorization();
        groupBuilder
            .MapPost(CreateRoom)
            .Produces<RoomResponse>(StatusCodes.Status201Created)
            .RequireAuthorization()
            .WithIdempotency(Capabilities.PropertyManage, propertyScoped: true);
        groupBuilder
            .MapPut(UpdateRoom, "/{roomId:guid}")
            .Produces<RoomResponse>(StatusCodes.Status200OK)
            .RequireAuthorization();
        groupBuilder
            .MapPost(DeactivateRoom, "/{roomId:guid}/deactivate")
            .Produces<RoomResponse>(StatusCodes.Status200OK)
            .RequireAuthorization();
        groupBuilder
            .MapPost(ReactivateRoom, "/{roomId:guid}/reactivate")
            .Produces<RoomResponse>(StatusCodes.Status200OK)
            .RequireAuthorization();
    }

    [EndpointSummary("Get Room")]
    [EndpointDescription(
        "Return Room details within the selected Property. Requires contextual property.read permission. Missing Rooms and Rooms outside the selected Property return 404. Current occupant count remains null until Occupancy is implemented."
    )]
    public static async Task<IResult> GetRoom(
        Guid propertyId,
        Guid roomId,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(new GetRoomQuery(propertyId, roomId), cancellationToken);
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Ok(mapper.Map<RoomReadResponse>(result.Value));
    }

    [EndpointSummary("List Rooms")]
    [EndpointDescription(
        "Return a paginated Room list within the selected Property. Requires contextual property.read permission. Building, Floor, exact type label, status, code search and availability filters combine with AND. availableOnly=true selects available Rooms. independentOnly=true selects Rooms with neither Building nor Floor and cannot combine with buildingId or floorId; omitted or false adds no location restriction. Pagination defaults to page 1 and pageSize 20, with a maximum size of 100; totalCount reflects all matching Rooms before pagination."
    )]
    public static async Task<IResult> ListPropertyRooms(
        Guid propertyId,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken,
        [FromQuery] Guid? buildingId = null,
        [FromQuery] Guid? floorId = null,
        [FromQuery] string? typeLabel = null,
        [FromQuery] string? status = null,
        [FromQuery] string? search = null,
        [FromQuery] bool availableOnly = false,
        [FromQuery] bool independentOnly = false,
        [FromQuery] int page = PaginationDefaults.Page,
        [FromQuery] int pageSize = PaginationDefaults.PageSize
    )
    {
        var result = await sender.Send(
            new GetPropertyRoomsQuery(
                propertyId,
                buildingId,
                floorId,
                typeLabel,
                status,
                search,
                availableOnly,
                independentOnly
            )
            {
                Page = page,
                PageSize = pageSize,
            },
            cancellationToken
        );
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Ok(mapper.Map<PageResponse<RoomReadResponse>>(result.Value));
    }

    [EndpointSummary("Create Room")]
    [EndpointDescription(
        "Create a Room within the selected Property. Requires contextual property.manage permission and a code unique within that Property. Select both buildingId and floorId, or neither; all selected ancestors must belong to the Property branch and be active. Initial status must be available or inactive. Returns the created Room, its current version and a Location header pointing to its detail endpoint."
    )]
    public static async Task<IResult> CreateRoom(
        Guid propertyId,
        [FromBody] CreateRoomRequest request,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new CreateRoomCommand(
                propertyId,
                request.BuildingId,
                request.FloorId,
                request.Code,
                request.TypeLabel,
                request.Area,
                request.CurrentRentalAmount,
                request.Capacity,
                request.Status
            ),
            cancellationToken
        );
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Created(
                $"/api/v1/properties/{propertyId:D}/rooms/{result.Value.Id:D}",
                mapper.Map<RoomResponse>(result.Value)
            );
    }

    [EndpointSummary("Update Room")]
    [EndpointDescription(
        "Replace editable Room details within the selected Property. Requires contextual property.manage permission and the current version. Select both buildingId and floorId, or neither; omitted nullable area and location values are cleared. Selected ancestors must be active and match the Property branch. Property, code and status are not editable here. Returns the updated Room and version; a stale version returns 409 concurrency_conflict."
    )]
    public static async Task<IResult> UpdateRoom(
        Guid propertyId,
        Guid roomId,
        [FromBody] UpdateRoomRequest request,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new UpdateRoomCommand(
                propertyId,
                roomId,
                request.TypeLabel,
                request.Area,
                request.CurrentRentalAmount,
                request.Capacity,
                request.BuildingId,
                request.FloorId,
                request.Version
            ),
            cancellationToken
        );
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Ok(mapper.Map<RoomResponse>(result.Value));
    }

    [EndpointSummary("Deactivate Room")]
    [EndpointDescription(
        "Change an available Room to inactive within the selected Property. Requires contextual property.manage permission, the current version and a nonblank reason of at most 500 characters without control characters. Other current states return 409 lifecycle_conflict; a stale version returns 409 concurrency_conflict. Returns the Room and its committed version."
    )]
    public static Task<IResult> DeactivateRoom(
        Guid propertyId,
        Guid roomId,
        [FromBody] RoomLifecycleRequest request,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    ) => ChangeStatusAsync(propertyId, roomId, false, request, sender, mapper, cancellationToken);

    [EndpointSummary("Reactivate Room")]
    [EndpointDescription(
        "Change an inactive Room to available within the selected Property. Requires contextual property.manage permission, active selected ancestors, the current version and a nonblank reason of at most 500 characters without control characters. Invalid states or inactive ancestors return 409 lifecycle_conflict; a stale version returns 409 concurrency_conflict. Returns the Room and its committed version."
    )]
    public static Task<IResult> ReactivateRoom(
        Guid propertyId,
        Guid roomId,
        [FromBody] RoomLifecycleRequest request,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    ) => ChangeStatusAsync(propertyId, roomId, true, request, sender, mapper, cancellationToken);

    private static async Task<IResult> ChangeStatusAsync(
        Guid propertyId,
        Guid roomId,
        bool reactivate,
        RoomLifecycleRequest request,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new SetRoomStatusCommand(
                propertyId,
                roomId,
                reactivate,
                request.Reason,
                request.Version
            ),
            cancellationToken
        );
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Ok(mapper.Map<RoomResponse>(result.Value));
    }
}
