using AutoMapper;
using BHMS_Backend.Application.Common.Pagination;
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
            .RequireAuthorization();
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
                availableOnly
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

    public static Task<IResult> DeactivateRoom(
        Guid propertyId,
        Guid roomId,
        [FromBody] RoomLifecycleRequest request,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    ) => ChangeStatusAsync(propertyId, roomId, false, request, sender, mapper, cancellationToken);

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
