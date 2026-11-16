using AutoMapper;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Tenants.Commands.CreateTenant;
using BHMS_Backend.Application.Tenants.Queries.GetTenant;
using BHMS_Backend.Application.Tenants.Queries.SearchTenants;
using BHMS_Backend.Web.Contracts;
using Microsoft.AspNetCore.Mvc;

namespace BHMS_Backend.Web.Endpoints;

public sealed class Tenants : IEndpointGroup
{
    public static string? RoutePrefix => "/api/v1/properties/{propertyId:guid}/tenants";

    public static void Map(RouteGroupBuilder groupBuilder)
    {
        // Every response carries personal data, so no cache may keep it.
        groupBuilder.AddEndpointFilter<NoStoreFilter>();
        groupBuilder
            .MapPost(CreateTenant)
            .Produces<TenantCreatedResponse>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .WithIdempotency(Capabilities.TenantManage, propertyScoped: true, required: true);
        groupBuilder
            .MapPost(SearchTenants, "/search")
            .Produces<PageResponse<TenantSummaryResponse>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);
        groupBuilder
            .MapGet(GetTenant, "/{tenantId:guid}")
            .Produces<TenantResponse>(StatusCodes.Status200OK);
    }

    [EndpointSummary("Create Tenant")]
    [EndpointDescription(
        "Create a Tenant with an active preparation link at the selected Property. Requires contextual tenant.manage, plus tenant.sensitive.read when dateOfBirth, permanentAddress or identityDocument is set; a sensitive value without it returns 403 and is never dropped. The Idempotency-Key header is required. Only fullName is required. A duplicate identity document number returns 409 duplicate_resource without naming the existing Tenant. Returns only id, propertyId and version; load the detail route for the profile. Limited to 20 per minute per user."
    )]
    public static async Task<IResult> CreateTenant(
        Guid propertyId,
        [FromBody] CreateTenantRequest request,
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
            && TenantRateLimitPolicy.Reject(limits.Create, userId, http) is { } rejected
        )
        {
            return rejected;
        }
        var result = await sender.Send(
            new CreateTenantCommand(
                propertyId,
                request.FullName,
                request.Phone,
                request.Email,
                request.Gender,
                request.DateOfBirth,
                request.PermanentAddress,
                request.Occupation,
                request.WorkplaceOrSchool,
                request.Note,
                request.EmergencyContact is { } contact
                    ? new EmergencyContactInput(
                        contact.Name,
                        contact.Relationship,
                        contact.Phone,
                        contact.Email
                    )
                    : null,
                request.IdentityDocument is { } document
                    ? new IdentityDocumentInput(
                        document.Type,
                        document.Number,
                        document.IssueDate,
                        document.IssuePlace
                    )
                    : null
            ),
            cancellationToken
        );
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Created(
                $"/api/v1/properties/{propertyId:D}/tenants/{result.Value.Id:D}",
                mapper.Map<TenantCreatedResponse>(result.Value)
            );
    }

    [EndpointSummary("Search Tenants")]
    [EndpointDescription(
        "Search Tenants readable at the selected Property (active preparation link there). Requires contextual tenant.read; documentNumber also needs tenant.sensitive.read. fullName is an accent- and case-insensitive contains match, phone a contains match on digits, documentNumber an exact match. Criteria combine with AND; none lists every readable Tenant. Scope applies before filters, totalCount and paging. Ordered by normalized name, then id; page defaults to 1 and pageSize to 20, at most 100. Searches with a documentNumber are limited to 10 per minute per user."
    )]
    public static async Task<IResult> SearchTenants(
        Guid propertyId,
        [FromBody] SearchTenantsRequest request,
        ISender sender,
        IMapper mapper,
        IUser user,
        TenantRateLimitPolicy limits,
        HttpContext http,
        CancellationToken cancellationToken
    )
    {
        var query = new SearchTenantsQuery(
            propertyId,
            request.FullName,
            request.Phone,
            request.DocumentNumber
        )
        {
            Page = request.Page,
            PageSize = request.PageSize,
        };
        if (
            query.SearchesByDocumentNumber
            && user.Id is { } userId
            && TenantRateLimitPolicy.Reject(limits.DocumentSearch, userId, http) is { } rejected
        )
        {
            return rejected;
        }
        var result = await sender.Send(query, cancellationToken);
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Ok(mapper.Map<PageResponse<TenantSummaryResponse>>(result.Value));
    }

    [EndpointSummary("Get Tenant")]
    [EndpointDescription(
        "Return a Tenant readable at the selected Property. Requires contextual tenant.read. dateOfBirth, permanentAddress and identityDocument are omitted (the key is absent) without tenant.sensitive.read; a null value means not provided. A missing Tenant and one not readable at this Property return the same 404. No Contract or Occupancy data."
    )]
    public static async Task<IResult> GetTenant(
        Guid propertyId,
        Guid tenantId,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(new GetTenantQuery(propertyId, tenantId), cancellationToken);
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Ok(mapper.Map<TenantResponse>(result.Value));
    }
}
