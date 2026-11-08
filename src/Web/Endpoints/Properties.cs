using AutoMapper;
using BHMS_Backend.Application.Common.Pagination;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Properties.Commands.CreateProperty;
using BHMS_Backend.Application.Properties.Commands.SetPropertyStatus;
using BHMS_Backend.Application.Properties.Commands.UpdateProperty;
using BHMS_Backend.Application.Properties.Queries.GetProperties;
using BHMS_Backend.Application.Properties.Queries.GetProperty;
using BHMS_Backend.Web.Contracts;
using BHMS_Backend.Web.Infrastructure;
using Microsoft.AspNetCore.Mvc;

namespace BHMS_Backend.Web.Endpoints;

public sealed class Properties : IEndpointGroup
{
    public static string? RoutePrefix => "/api/v1/properties";

    public static void Map(RouteGroupBuilder groupBuilder)
    {
        groupBuilder
            .MapPost(Create)
            .Produces<PropertyResponse>(StatusCodes.Status201Created)
            .RequireAuthorization()
            .WithIdempotency(Capabilities.PropertyCreate, propertyScoped: false);
        groupBuilder
            .MapGet(List)
            .Produces<PageResponse<PropertySummaryResponse>>(StatusCodes.Status200OK)
            .RequireAuthorization();
        groupBuilder
            .MapGet(Detail, "/{propertyId:guid}")
            .Produces<PropertyResponse>(StatusCodes.Status200OK)
            .RequireAuthorization();
        groupBuilder
            .MapPut(Update, "/{propertyId:guid}")
            .Produces<PropertyResponse>(StatusCodes.Status200OK)
            .RequireAuthorization();
        groupBuilder
            .MapPost(Deactivate, "/{propertyId:guid}/deactivate")
            .Produces<PropertyStatusResponse>(StatusCodes.Status200OK)
            .RequireAuthorization();
        groupBuilder
            .MapPost(Reactivate, "/{propertyId:guid}/reactivate")
            .Produces<PropertyStatusResponse>(StatusCodes.Status200OK)
            .RequireAuthorization();
    }

    [EndpointSummary("Create Property")]
    [EndpointDescription(
        "Creates an active Property for a globally authorized actor and returns its business identity and concurrency version."
    )]
    public static async Task<IResult> Create(
        [FromBody] CreatePropertyRequest request,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new CreatePropertyCommand(
                request.Code,
                request.Name,
                request.Address,
                request.Description
            ),
            cancellationToken
        );

        if (result.IsFailure)
        {
            return result.Error.ToHttpResult();
        }
        return TypedResults.Created(
            $"/api/v1/properties/{result.Value.Id:D}",
            mapper.Map<PropertyResponse>(result.Value)
        );
    }

    [EndpointSummary("List Properties")]
    [EndpointDescription(
        "Returns a paginated list of Properties visible to the authenticated actor. Supports optional search by code or name, status filtering, and page sizes from 1 to 100. Requires the property.read capability."
    )]
    public static async Task<IResult> List(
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
            new GetPropertiesQuery(search, status) { Page = page, PageSize = pageSize },
            cancellationToken
        );
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Ok(mapper.Map<PageResponse<PropertySummaryResponse>>(result.Value));
    }

    [EndpointSummary("Get Property")]
    [EndpointDescription(
        "Returns the Property identified by propertyId when it is visible to the authenticated actor. Requires the property.read capability; missing and out-of-scope Properties return not found."
    )]
    public static async Task<IResult> Detail(
        Guid propertyId,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(new GetPropertyQuery(propertyId), cancellationToken);
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Ok(mapper.Map<PropertyResponse>(result.Value));
    }

    [EndpointSummary("Update Property")]
    [EndpointDescription(
        "Updates a Property's name, address, and description using the supplied concurrency version. The business code is immutable. Requires property.manage capability and access to the target Property."
    )]
    public static async Task<IResult> Update(
        Guid propertyId,
        [FromBody] UpdatePropertyRequest request,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new UpdatePropertyCommand(
                propertyId,
                request.Name,
                request.Address,
                request.Description,
                request.Version
            ),
            cancellationToken
        );
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Ok(mapper.Map<PropertyResponse>(result.Value));
    }

    [EndpointSummary("Deactivate Property")]
    [EndpointDescription(
        "Deactivates an active Property and records the required reason, using the supplied concurrency version. Requires property.create capability and global Property management scope."
    )]
    public static async Task<IResult> Deactivate(
        Guid propertyId,
        [FromBody] PropertyLifecycleRequest request,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new SetPropertyStatusCommand(propertyId, false, request.Reason, request.Version),
            cancellationToken
        );
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Ok(mapper.Map<PropertyStatusResponse>(result.Value));
    }

    [EndpointSummary("Reactivate Property")]
    [EndpointDescription(
        "Reactivates an inactive Property and records the required reason, using the supplied concurrency version. Requires property.create capability and global Property management scope."
    )]
    public static async Task<IResult> Reactivate(
        Guid propertyId,
        [FromBody] PropertyLifecycleRequest request,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new SetPropertyStatusCommand(propertyId, true, request.Reason, request.Version),
            cancellationToken
        );
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Ok(mapper.Map<PropertyStatusResponse>(result.Value));
    }
}
