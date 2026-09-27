using BHMS_Backend.Application.Properties.Commands.CreateProperty;
using BHMS_Backend.Application.Properties.Commands.UpdateProperty;
using BHMS_Backend.Application.Properties.Commands.PropertyLifecycle;
using BHMS_Backend.Application.Properties.Queries.GetProperty;
using BHMS_Backend.Application.Properties.Queries.ListProperties;
using BHMS_Backend.Application.Properties.Queries;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace BHMS_Backend.Web.Endpoints;

public sealed class Properties : IEndpointGroup
{
    public static string? RoutePrefix => "/api/v1/properties";

    public static void Map(RouteGroupBuilder groupBuilder)
    {
        groupBuilder.MapGet(List, "").RequireAuthorization();
        groupBuilder.MapGet(Get, "{id:guid}").RequireAuthorization();
        groupBuilder.MapPost(Create)
            .RequireAuthorization();
        groupBuilder.MapPut(Update, "{id:guid}").RequireAuthorization();
        groupBuilder.MapPost(Deactivate, "{id:guid}/deactivate").RequireAuthorization();
        groupBuilder.MapPost(Reactivate, "{id:guid}/reactivate").RequireAuthorization();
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

    [EndpointSummary("List Properties")]
    [EndpointDescription("Returns a paged Property list after applying the caller's authoritative Property scope.")]
    public static async Task<Ok<PropertyPage>> List(
        [AsParameters] ListPropertiesRequest request,
        ISender sender,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await sender.Send(new ListPropertiesQuery(
            request.Search, request.Status, request.Page, request.PageSize), cancellationToken));

    [EndpointSummary("Get Property")]
    [EndpointDescription("Returns a Property visible in the caller's authoritative Property scope.")]
    public static async Task<Ok<PropertyDto>> Get(
        Guid id,
        ISender sender,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await sender.Send(new GetPropertyQuery(id), cancellationToken));

    [EndpointSummary("Update Property")]
    [EndpointDescription("Updates Property details while preserving its immutable code and enforcing the supplied version.")]
    public static async Task<Ok<PropertyDto>> Update(
        Guid id,
        [FromBody] UpdatePropertyRequest request,
        ISender sender,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await sender.Send(new UpdatePropertyCommand(
            id, request.Name, request.Address, request.Description, request.Version), cancellationToken));

    [EndpointSummary("Deactivate Property")]
    [EndpointDescription("Deactivates a Property after verifying global management scope and absence of active descendants.")]
    public static async Task<Ok<PropertyDto>> Deactivate(
        Guid id,
        [FromBody] PropertyLifecycleRequest request,
        ISender sender,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await sender.Send(new DeactivatePropertyCommand(
            id, request.Version, request.Reason), cancellationToken));

    [EndpointSummary("Reactivate Property")]
    [EndpointDescription("Reactivates an inactive Property with a required business reason and current version.")]
    public static async Task<Ok<PropertyDto>> Reactivate(
        Guid id,
        [FromBody] PropertyLifecycleRequest request,
        ISender sender,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await sender.Send(new ReactivatePropertyCommand(
            id, request.Version, request.Reason), cancellationToken));
}

public sealed record CreatePropertyRequest(
    string Code,
    string Name,
    string? Address,
    string? Description);

public sealed record ListPropertiesRequest(
    string? Search = null,
    string? Status = null,
    int Page = 1,
    int PageSize = 20);

public sealed record UpdatePropertyRequest(
    string Name,
    string? Address,
    string? Description,
    uint Version);

public sealed record PropertyLifecycleRequest(uint Version, string Reason);
