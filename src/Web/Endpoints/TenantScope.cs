using AutoMapper;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Tenants.Queries.SearchTenantsInScope;
using BHMS_Backend.Web.Contracts;
using Microsoft.AspNetCore.Mvc;

namespace BHMS_Backend.Web.Endpoints;

/// <summary>Owner-only Tenant routes that work across every Property of the management scope.</summary>
public sealed class TenantScope : IEndpointGroup
{
    public static string? RoutePrefix => "/api/v1/tenants";

    public static void Map(RouteGroupBuilder groupBuilder)
    {
        // Every response carries personal data, so no cache may keep it.
        groupBuilder.AddEndpointFilter<NoStoreFilter>();
        groupBuilder
            .MapPost(SearchTenantsInScope, "/search")
            .Produces<PageResponse<TenantSummaryResponse>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);
    }

    [EndpointSummary("Search Tenants in the whole scope")]
    [EndpointDescription(
        "Owner only: search every Tenant of the management scope, to link an existing one to a Property. At least one of fullName, phone and documentNumber is required. fullName is an accent- and case-insensitive contains match, phone a contains match on digits, documentNumber an exact match; criteria combine with AND. Ordered by normalized name, then id; page defaults to 1 and pageSize to 20, at most 100. Every request counts against the document-number limit of 10 per minute per user."
    )]
    public static async Task<IResult> SearchTenantsInScope(
        [FromBody] SearchTenantsRequest request,
        ISender sender,
        IMapper mapper,
        IUser user,
        TenantRateLimitPolicy limits,
        HttpContext http,
        CancellationToken cancellationToken
    )
    {
        if (
            user.Id is { } userId
            && TenantRateLimitPolicy.Reject(limits.DocumentSearch, userId, http) is { } rejected
        )
        {
            return rejected;
        }
        var result = await sender.Send(
            new SearchTenantsInScopeQuery(request.FullName, request.Phone, request.DocumentNumber)
            {
                Page = request.Page,
                PageSize = request.PageSize,
            },
            cancellationToken
        );
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Ok(mapper.Map<PageResponse<TenantSummaryResponse>>(result.Value));
    }
}
