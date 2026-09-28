using BHMS_Backend.Application.Properties;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace BHMS_Backend.Web.Endpoints;

public sealed class Rooms : IEndpointGroup
{
    public static string? RoutePrefix => "/api/v1/rooms";

    public static void Map(RouteGroupBuilder group)
    {
        group.MapGet(ListRooms, "").RequireAuthorization();
        group.MapGet(GetRoom, "{id:guid}").RequireAuthorization();
        group.MapPost(CreateRoom, "").RequireAuthorization();
        group.MapPut(UpdateRoom, "{id:guid}").RequireAuthorization();
        group.MapPost(DeactivateRoom, "{id:guid}/deactivate").RequireAuthorization();
        group.MapPost(ReactivateRoom, "{id:guid}/reactivate").RequireAuthorization();
    }

    public static async Task<Ok<RoomPage>> ListRooms(
        [AsParameters] RoomListRequest request,
        ISender sender,
        CancellationToken cancellationToken)
    {
        var query = new ListRoomsQuery(
            request.Search,
            request.PropertyId,
            request.BuildingId,
            request.FloorId,
            request.TypeLabel,
            request.Status,
            request.AvailableOnly,
            request.Page,
            request.PageSize);
        var roomPage = await sender.Send(query, cancellationToken);

        return TypedResults.Ok(roomPage);
    }

    public static async Task<Ok<RoomDetailDto>> GetRoom(
        Guid id,
        ISender sender,
        CancellationToken cancellationToken)
    {
        var query = new GetRoomQuery(id);
        var roomDetail = await sender.Send(query, cancellationToken);

        return TypedResults.Ok(roomDetail);
    }

    public static async Task<Ok<RoomDto>> UpdateRoom(
        Guid id,
        [FromBody] UpdateRoomRequest request,
        ISender sender,
        CancellationToken cancellationToken)
    {
        var command = new UpdateRoomCommand(
            id,
            request.TypeLabel,
            request.Area,
            request.CurrentRentAmount,
            request.Capacity,
            request.BuildingId,
            request.FloorId,
            request.Version);
        var room = await sender.Send(command, cancellationToken);

        return TypedResults.Ok(room);
    }

    public static async Task<Ok<RoomDto>> DeactivateRoom(
        Guid id,
        [FromBody] RoomLifecycleRequest request,
        ISender sender,
        CancellationToken cancellationToken)
    {
        var command = new DeactivateRoomCommand(id, request.Version, request.Reason);
        var room = await sender.Send(command, cancellationToken);

        return TypedResults.Ok(room);
    }

    public static async Task<Ok<RoomDto>> ReactivateRoom(
        Guid id,
        [FromBody] RoomLifecycleRequest request,
        ISender sender,
        CancellationToken cancellationToken)
    {
        var command = new ReactivateRoomCommand(id, request.Version, request.Reason);
        var room = await sender.Send(command, cancellationToken);

        return TypedResults.Ok(room);
    }

    [EndpointSummary("Create Room")]
    [EndpointDescription("Creates an available or inactive Room under an active Property and optional matching Building/Floor hierarchy.")]
    public static async Task<Created<RoomDto>> CreateRoom(
        [FromBody] CreateRoomRequest request,
        ISender sender,
        CancellationToken cancellationToken)
    {
        var command = new CreateRoomCommand(
            request.PropertyId,
            request.BuildingId,
            request.FloorId,
            request.Code,
            request.TypeLabel,
            request.Area,
            request.CurrentRentAmount,
            request.Currency,
            request.Capacity,
            request.Status);
        var result = await sender.Send(command, cancellationToken);
        return TypedResults.Created($"/api/v1/rooms/{result.Id:D}", result);
    }
}

public sealed record CreateRoomRequest(
    Guid PropertyId,
    Guid? BuildingId,
    Guid? FloorId,
    string Code,
    string TypeLabel,
    decimal? Area,
    long CurrentRentAmount,
    string Currency,
    int Capacity,
    string Status);

public sealed record UpdateRoomRequest(
    string TypeLabel,
    decimal? Area,
    long CurrentRentAmount,
    int Capacity,
    Guid? BuildingId,
    Guid? FloorId,
    uint Version);

public sealed record RoomLifecycleRequest(uint Version, string Reason);

public sealed record RoomListRequest(
    string? Search = null,
    Guid? PropertyId = null,
    Guid? BuildingId = null,
    Guid? FloorId = null,
    string? TypeLabel = null,
    string? Status = null,
    bool AvailableOnly = false,
    int Page = 1,
    int PageSize = 20);
