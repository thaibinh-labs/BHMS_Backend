using AutoMapper;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Tenants.Commands.CreateTenant;
using BHMS_Backend.Application.Tenants.Commands.DeactivateTenant;
using BHMS_Backend.Application.Tenants.Commands.EndTenantLink;
using BHMS_Backend.Application.Tenants.Commands.LinkTenant;
using BHMS_Backend.Application.Tenants.Commands.ReactivateTenant;
using BHMS_Backend.Application.Tenants.Commands.RemoveTenantAttachment;
using BHMS_Backend.Application.Tenants.Commands.SetTenantAttachment;
using BHMS_Backend.Application.Tenants.Commands.UpdateTenant;
using BHMS_Backend.Application.Tenants.Queries.GetTenant;
using BHMS_Backend.Application.Tenants.Queries.GetTenantAttachment;
using BHMS_Backend.Application.Tenants.Queries.GetTenantContractRoles;
using BHMS_Backend.Application.Tenants.Queries.GetTenantOccupancies;
using BHMS_Backend.Application.Tenants.Queries.SearchTenants;
using BHMS_Backend.Web.Contracts;
using Microsoft.AspNetCore.Mvc;

namespace BHMS_Backend.Web.Endpoints;

public sealed class Tenants : IEndpointGroup
{
    private const long AttachmentRequestLimit = 6 * 1024 * 1024;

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
            .Produces<PageResponse<TenantSummaryResponse>>(StatusCodes.Status200OK);
        groupBuilder
            .MapGet(GetTenant, "/{tenantId:guid}")
            .Produces<TenantResponse>(StatusCodes.Status200OK);
        groupBuilder
            .MapPut(UpdateTenant, "/{tenantId:guid}")
            .Produces<TenantUpdatedResponse>(StatusCodes.Status200OK);
        groupBuilder
            .MapPost(LinkTenant, "/{tenantId:guid}/link")
            .Produces<TenantUpdatedResponse>(StatusCodes.Status200OK);
        groupBuilder
            .MapPost(EndTenantLink, "/{tenantId:guid}/end-link")
            .Produces<TenantUpdatedResponse>(StatusCodes.Status200OK);
        groupBuilder
            .MapPost(DeactivateTenant, "/{tenantId:guid}/deactivate")
            .Produces<TenantUpdatedResponse>(StatusCodes.Status200OK);
        groupBuilder
            .MapPost(ReactivateTenant, "/{tenantId:guid}/reactivate")
            .Produces<TenantUpdatedResponse>(StatusCodes.Status200OK);
        groupBuilder
            .MapGet(GetTenantContractRoles, "/{tenantId:guid}/contract-roles")
            .Produces<IReadOnlyList<TenantContractRoleResponse>>(StatusCodes.Status200OK);
        groupBuilder
            .MapGet(GetTenantOccupancies, "/{tenantId:guid}/occupancies")
            .Produces<IReadOnlyList<TenantOccupancyResponse>>(StatusCodes.Status200OK);
        groupBuilder
            .MapPut(SetTenantAttachment, "/{tenantId:guid}/attachments/{side}")
            .Produces<TenantUpdatedResponse>(StatusCodes.Status200OK)
            // A little over the 5 MB file limit, so a larger file is a 400 and a huge one never loads.
            .WithMetadata(new RequestSizeLimitAttribute(AttachmentRequestLimit));
        groupBuilder
            .MapDelete(RemoveTenantAttachment, "/{tenantId:guid}/attachments/{side}")
            .Produces<TenantUpdatedResponse>(StatusCodes.Status200OK);
        groupBuilder
            .MapGet(GetTenantAttachment, "/{tenantId:guid}/attachments/{side}")
            .Produces(StatusCodes.Status200OK);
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
        "Search Tenants readable at the selected Property (active preparation link there). Requires contextual tenant.read; documentNumber also needs tenant.sensitive.read. fullName is an accent- and case-insensitive contains match, phone a contains match on digits, documentNumber an exact match. Criteria combine with AND; none lists every readable Tenant. Scope applies before filters, totalCount and paging. Ordered by normalized name, then id; page defaults to 1 and pageSize to 20, at most 100."
    )]
    public static async Task<IResult> SearchTenants(
        Guid propertyId,
        [FromBody] SearchTenantsRequest request,
        ISender sender,
        IMapper mapper,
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

    [EndpointSummary("Update Tenant")]
    [EndpointDescription(
        "Replace every editable profile field of a Tenant readable at the selected Property. Requires contextual tenant.manage, plus tenant.sensitive.read when dateOfBirth, permanentAddress or identityDocument is set; such a value without it returns 403. Without tenant.sensitive.read, send those members as null to keep the stored values. With it, null clears them. Every member, the current version and a business reason are required; a stale version returns 409 concurrency_conflict. Replacing or clearing the identity document frees the old number at once; a number held by another Tenant returns 409 duplicate_resource. An update that changes nothing returns the unchanged version and writes no audit. Returns only id, propertyId and version; load the detail route for the profile."
    )]
    public static async Task<IResult> UpdateTenant(
        Guid propertyId,
        Guid tenantId,
        [FromBody] UpdateTenantRequest request,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new UpdateTenantCommand(
                propertyId,
                tenantId,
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
                    : null,
                request.Version,
                request.Reason
            ),
            cancellationToken
        );
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Ok(mapper.Map<TenantUpdatedResponse>(result.Value));
    }

    [EndpointSummary("Link Tenant")]
    [EndpointDescription(
        "Owner only: link an existing Tenant, found anywhere in the management scope, to the selected Property. Requires the current version; a stale version returns 409 concurrency_conflict and a Tenant already actively linked here returns 409 lifecycle_conflict. A Tenant linked before and since ended may be linked again. Returns only id, propertyId and the new version."
    )]
    public static async Task<IResult> LinkTenant(
        Guid propertyId,
        Guid tenantId,
        [FromBody] LinkTenantRequest request,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new LinkTenantCommand(propertyId, tenantId, request.Version),
            cancellationToken
        );
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Ok(mapper.Map<TenantUpdatedResponse>(result.Value));
    }

    [EndpointSummary("End Tenant link")]
    [EndpointDescription(
        "End the Tenant's active link at the selected Property. Requires contextual tenant.manage and the current version; the reason is optional. The last active link of a Tenant cannot be ended and returns 409 lifecycle_conflict. A Tenant without an active link here returns 404. Ending a link grants no read access and does not clear the shared flag. Returns only id, propertyId and the new version."
    )]
    public static async Task<IResult> EndTenantLink(
        Guid propertyId,
        Guid tenantId,
        [FromBody] EndTenantLinkRequest request,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new EndTenantLinkCommand(propertyId, tenantId, request.Version, request.Reason),
            cancellationToken
        );
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Ok(mapper.Map<TenantUpdatedResponse>(result.Value));
    }

    [EndpointSummary("Add or replace a Tenant file")]
    [EndpointDescription(
        "Add or replace the front or back file of the Tenant's identity document. The file is the raw request body, whatever its Content-Type, and the Tenant version is the version query parameter. Requires contextual tenant.manage and tenant.sensitive.read, and only the Owner on a shared Tenant. At most 5 MB; JPEG, PNG, WebP, GIF, BMP, TIFF, HEIC/HEIF and PDF are accepted, judged by the file's first bytes. A Tenant without an identity document returns 409 lifecycle_conflict and a stale version 409 concurrency_conflict. Replacing deletes the old file. Returns only id, propertyId and the new version."
    )]
    public static async Task<IResult> SetTenantAttachment(
        Guid propertyId,
        Guid tenantId,
        string side,
        [FromQuery] uint version,
        HttpContext http,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        // Buffered so the content check can read the first bytes and then store the whole file.
        // The request size limit bounds it, and its length is the file size.
        await using var content = new MemoryStream();
        await http.Request.Body.CopyToAsync(content, cancellationToken);
        content.Position = 0;
        var result = await sender.Send(
            new SetTenantAttachmentCommand(
                propertyId,
                tenantId,
                side,
                version,
                content,
                content.Length
            ),
            cancellationToken
        );
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Ok(mapper.Map<TenantUpdatedResponse>(result.Value));
    }

    [EndpointSummary("Deactivate Tenant")]
    [EndpointDescription(
        "Deactivate a Tenant readable at the selected Property so it can no longer be chosen for new work. Requires contextual tenant.manage, the current version and a reason, and only the Owner on a shared Tenant. A Tenant that is a member of an active Contract, or has a current stay, anywhere returns 409 lifecycle_conflict; a member of a draft or pending Contract is not blocked. The profile, links and history stay. Deactivating an inactive Tenant changes nothing and writes no audit. A stale version returns 409 concurrency_conflict. Returns only id, propertyId and version."
    )]
    public static async Task<IResult> DeactivateTenant(
        Guid propertyId,
        Guid tenantId,
        [FromBody] TenantStatusRequest request,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new DeactivateTenantCommand(propertyId, tenantId, request.Reason, request.Version),
            cancellationToken
        );
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Ok(mapper.Map<TenantUpdatedResponse>(result.Value));
    }

    [EndpointSummary("Reactivate Tenant")]
    [EndpointDescription(
        "Reactivate an inactive Tenant readable at the selected Property. Requires contextual tenant.manage, the current version and a reason, and only the Owner on a shared Tenant. Reactivating an active Tenant changes nothing and writes no audit. A stale version returns 409 concurrency_conflict. Returns only id, propertyId and version."
    )]
    public static async Task<IResult> ReactivateTenant(
        Guid propertyId,
        Guid tenantId,
        [FromBody] TenantStatusRequest request,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new ReactivateTenantCommand(propertyId, tenantId, request.Reason, request.Version),
            cancellationToken
        );
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Ok(mapper.Map<TenantUpdatedResponse>(result.Value));
    }

    [EndpointSummary("Get Tenant Contract roles")]
    [EndpointDescription(
        "List the Contract roles of a Tenant readable at the selected Property, current and past, newest start first: contract code and status, the role (primary_contract_holder or co_tenant), the Room and the dates. Only Contracts of this Property. Requires contextual tenant.read and contract.read. A separate read from the profile, so the profile loads even if this fails. A Tenant not readable here returns 404."
    )]
    public static async Task<IResult> GetTenantContractRoles(
        Guid propertyId,
        Guid tenantId,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new GetTenantContractRolesQuery(propertyId, tenantId),
            cancellationToken
        );
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Ok(mapper.Map<IReadOnlyList<TenantContractRoleResponse>>(result.Value));
    }

    [EndpointSummary("Get Tenant Occupancy history")]
    [EndpointDescription(
        "List the stays of a Tenant readable at the selected Property, newest start first: planned, active, ended and cancelled, with the Contract, the Room and the dates. endDate is the first day the Tenant is no longer there. Only Contracts of this Property. Requires contextual tenant.read and contract.read. A separate read from the profile. A Tenant not readable here returns 404."
    )]
    public static async Task<IResult> GetTenantOccupancies(
        Guid propertyId,
        Guid tenantId,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new GetTenantOccupanciesQuery(propertyId, tenantId),
            cancellationToken
        );
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Ok(mapper.Map<IReadOnlyList<TenantOccupancyResponse>>(result.Value));
    }

    [EndpointSummary("Remove a Tenant file")]
    [EndpointDescription(
        "Remove the front or back file and delete it from storage. Requires contextual tenant.manage and tenant.sensitive.read, the current version in the query string, and only the Owner on a shared Tenant. A side with no file returns 404. Returns only id, propertyId and the new version."
    )]
    public static async Task<IResult> RemoveTenantAttachment(
        Guid propertyId,
        Guid tenantId,
        string side,
        [FromQuery] uint version,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new RemoveTenantAttachmentCommand(propertyId, tenantId, side, version),
            cancellationToken
        );
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Ok(mapper.Map<TenantUpdatedResponse>(result.Value));
    }

    [EndpointSummary("Download a Tenant file")]
    [EndpointDescription(
        "Return the front or back file with the content type the server detected. Requires contextual tenant.read and tenant.sensitive.read. The file is never public and is never cached. A Tenant not readable here, or a side with no file, returns the same 404."
    )]
    public static async Task<IResult> GetTenantAttachment(
        Guid propertyId,
        Guid tenantId,
        string side,
        ISender sender,
        HttpContext http,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new GetTenantAttachmentQuery(propertyId, tenantId, side),
            cancellationToken
        );
        if (result.IsFailure)
        {
            return result.Error.ToHttpResult();
        }
        // Saved as a file, never rendered by the browser, and never sniffed into another type.
        http.Response.Headers.ContentDisposition = "attachment";
        http.Response.Headers.XContentTypeOptions = "nosniff";

        return TypedResults.Stream(result.Value.Content, result.Value.ContentType);
    }
}
