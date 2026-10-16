using BHMS_Backend.Application.Common.Pagination;
using BHMS_Backend.Application.Properties.Commands.CreateProperty;
using BHMS_Backend.Application.Properties.Commands.UpdateProperty;
using BHMS_Backend.Application.Properties.Commands.SetPropertyStatus;
using BHMS_Backend.Application.Properties.Queries.GetProperties;
using BHMS_Backend.Application.Properties.Queries.GetProperty;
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
        groupBuilder.MapGet(List).RequireAuthorization();
        groupBuilder.MapGet(Detail, "/{propertyId:guid}").RequireAuthorization();
        groupBuilder.MapPut(Update, "/{propertyId:guid}").RequireAuthorization();
        groupBuilder.MapPost(Deactivate, "/{propertyId:guid}/deactivate").RequireAuthorization();
        groupBuilder.MapPost(Reactivate, "/{propertyId:guid}/reactivate").RequireAuthorization();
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
    [EndpointDescription(
        "Returns a paginated list of Properties visible to the authenticated actor. Supports optional search by code or name, status filtering, and page sizes from 1 to 100. Requires the property.read capability.")]
    public static Task<PagedResult<PropertyListItem>> List(
        ISender sender,
        CancellationToken cancellationToken,
        [FromQuery] string? search = null,
        [FromQuery] string? status = null,
        [FromQuery] int page = PaginationDefaults.Page,
        [FromQuery] int pageSize = PaginationDefaults.PageSize)
    {
        return sender.Send(new GetPropertiesQuery(search, status)
        {
            Page = page,
            PageSize = pageSize,
        }, cancellationToken);
    }

    [EndpointSummary("Get Property")]
    [EndpointDescription(
        "Returns the Property identified by propertyId when it is visible to the authenticated actor. Requires the property.read capability; missing and out-of-scope Properties return not found.")]
    public static Task<CreatePropertyResult> Detail(
        Guid propertyId,
        ISender sender,
        CancellationToken cancellationToken)
    {
        return sender.Send(new GetPropertyQuery(propertyId), cancellationToken);
    }

    [EndpointSummary("Update Property")]
    [EndpointDescription(
        "Updates a Property's name, address, and description using the supplied concurrency version. The business code is immutable. Requires property.manage capability and access to the target Property.")]
    public static Task<CreatePropertyResult> Update(
        Guid propertyId,
        [FromBody] UpdatePropertyRequest request,
        ISender sender,
        CancellationToken cancellationToken)
    {
        return sender.Send(new UpdatePropertyCommand(propertyId, request.Name,
            request.Address, request.Description, request.Version), cancellationToken);
    }

    [EndpointSummary("Deactivate Property")]
    [EndpointDescription(
        "Deactivates an active Property and records the required reason, using the supplied concurrency version. Requires property.create capability and global Property management scope.")]
    public static Task<PropertyStatusResult> Deactivate(
        Guid propertyId,
        [FromBody] PropertyLifecycleRequest request,
        ISender sender,
        CancellationToken cancellationToken)
    {
        return sender.Send(new SetPropertyStatusCommand(propertyId, false, request.Reason,
            request.Version), cancellationToken);
    }

    [EndpointSummary("Reactivate Property")]
    [EndpointDescription(
        "Reactivates an inactive Property and records the required reason, using the supplied concurrency version. Requires property.create capability and global Property management scope.")]
    public static Task<PropertyStatusResult> Reactivate(
        Guid propertyId,
        [FromBody] PropertyLifecycleRequest request,
        ISender sender,
        CancellationToken cancellationToken)
    {
        return sender.Send(new SetPropertyStatusCommand(propertyId, true, request.Reason,
            request.Version), cancellationToken);
    }
}

public sealed record CreatePropertyRequest(
    string Code,
    string Name,
    string? Address,
    string? Description);

public sealed record UpdatePropertyRequest(string Name, string? Address, string? Description, uint Version);

public sealed record PropertyLifecycleRequest(string Reason, uint Version);
