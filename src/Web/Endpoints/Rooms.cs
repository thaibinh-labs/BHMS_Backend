using AutoMapper;
using BHMS_Backend.Application.Properties.Rooms.Commands.CreateRoom;
using BHMS_Backend.Web.Contracts;
using BHMS_Backend.Web.Infrastructure;
using Microsoft.AspNetCore.Mvc;

namespace BHMS_Backend.Web.Endpoints;

public sealed class Rooms : IEndpointGroup
{
    public static string? RoutePrefix => "/api/v1/rooms";

    public static void Map(RouteGroupBuilder groupBuilder)
    {
        groupBuilder
            .MapPost(CreateRoom)
            .Produces<RoomResponse>(StatusCodes.Status201Created)
            .RequireAuthorization();
    }

    [EndpointSummary("Create Room")]
    public static async Task<IResult> CreateRoom(
        [FromBody] CreateRoomRequest request,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new CreateRoomCommand(
                request.PropertyId,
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
                $"/api/v1/rooms/{result.Value.Id:D}",
                mapper.Map<RoomResponse>(result.Value)
            );
    }
}
