using BHMS_Backend.Application.Properties.Commands.CreateProperty;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace BHMS_Backend.Web.Endpoints;

public sealed class Properties : IEndpointGroup
{
    public static string? RoutePrefix => "/api/v1/properties";

    public static void Map(RouteGroupBuilder groupBuilder)
    {
        groupBuilder.MapPost(Create)
            .RequireAuthorization();
    }

    [EndpointSummary("Create Property")]
    [EndpointDescription(
        "Creates an active Property for a globally authorized actor and returns its business identity and concurrency version.")]
    public static async Task<Created<CreatePropertyResult>> Create(
        [FromBody] CreatePropertyRequest request,
        ISender sender,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(new CreatePropertyCommand(
            request.Code,
            request.Name,
            request.Address,
            request.Description), cancellationToken);

        return TypedResults.Created($"/api/v1/properties/{result.Id:D}", result);
    }
}

public sealed record CreatePropertyRequest(
    string Code,
    string Name,
    string? Address,
    string? Description);
