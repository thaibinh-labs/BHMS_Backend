using AutoMapper;
using BHMS_Backend.Application.Tenants.Queries.SearchTenantsInScope;
using BHMS_Backend.Web.Contracts;
using BHMS_Backend.Web.Infrastructure.RateLimiting;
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
            .WithRateLimit(RateLimitPolicies.SensitiveSearch);
    }

    [EndpointSummary("Search Tenants in the whole scope")]
    [EndpointDescription(
        "Owner only: search every Tenant of the management scope, to link an existing one to a Property. At least one of fullName, phone and documentNumber is required, unless notLinkedToPropertyId is given: then the search lists the Tenants with no active link at that Property, so the Owner can pick one to link, and every criterion is optional. fullName is an accent- and case-insensitive contains match, phone a contains match on digits, documentNumber an exact match; criteria combine with AND. Ordered by normalized name, then id; page defaults to 1 and pageSize to 20, at most 100."
    )]
    public static async Task<IResult> SearchTenantsInScope(
        [FromBody] SearchTenantsInScopeRequest request,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new SearchTenantsInScopeQuery(
                request.FullName,
                request.Phone,
                request.DocumentNumber,
                request.NotLinkedToPropertyId
            )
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
