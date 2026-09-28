using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace BHMS_Backend.Web.Endpoints;

public sealed class AuditEvents : IEndpointGroup
{
    public static string? RoutePrefix => "/api/v1/audit-events";

    public static void Map(RouteGroupBuilder group)
    {
        group.MapGet(SearchAuditEvents, "")
            .RequireAuthorization();
    }

    [EndpointSummary("Search audit events")]
    [EndpointDescription("Returns audit events within the caller's authoritative Property scope.")]
    public static async Task<Ok<AuditReadPage>> SearchAuditEvents(
        [AsParameters] AuditEventsRequest request,
        ISender sender,
        CancellationToken cancellationToken)
    {
        var query = new SearchAuditEventsQuery(
            request.PropertyId,
            request.ResourceType,
            request.ResourceId,
            request.Action,
            request.Outcome,
            request.Page,
            request.PageSize);
        var auditPage = await sender.Send(query, cancellationToken);

        return TypedResults.Ok(auditPage);
    }
}

public sealed record AuditEventsRequest(
    Guid? PropertyId = null,
    string? ResourceType = null,
    Guid? ResourceId = null,
    string? Action = null,
    string? Outcome = null,
    int Page = 1,
    int PageSize = 20);
