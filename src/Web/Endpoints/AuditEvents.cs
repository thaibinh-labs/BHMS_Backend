using BHMS_Backend.Application.Audit;
using BHMS_Backend.Application.Common.Auditing;

namespace BHMS_Backend.Web.Endpoints;

public sealed class AuditEvents : IEndpointGroup
{
    public static string? RoutePrefix => "/api/v1/audit-events";

    public static void Map(RouteGroupBuilder group)
    {
        Configure(group.MapGet("", List));
        Configure(group.MapGet("/{eventId:guid}", Detail));
        Configure(group.MapGet("/actors", Actors));
        Configure(group.MapGet("/filter-options", FilterOptions));

        group.AddEndpointFilter(async (context, next) =>
        {
            context.HttpContext.Response.Headers.CacheControl = "private, no-store";

            return await next(context);
        });
    }

    private static void Configure(RouteHandlerBuilder endpoint) =>
        endpoint.RequireAuthorization()
        .ProducesProblem(400)
        .ProducesProblem(401)
        .ProducesProblem(403)
        .ProducesProblem(404);

    [EndpointSummary("Search audit history")]
    [EndpointDescription("Applies current audit.read Property scope before exact filters and cursor pagination. " +
        "Defaults to seven days; exact resource/workflow history can span all time. Default limit 50, maximum 100. " +
        "Dates are paired, with an inclusive start and exclusive end. No totals or numbered pages. " +
        "Continuations reuse protected filters; changes require a new search. " +
        "Invalid or stale cursors return 400 validation_failed; no audit access returns 403 and inaccessible Properties return 404.")]
    public static Task<AuditPage<AuditSummary>> List(
        [AsParameters] GetAuditEventsQuery query,
        ISender sender,
        CancellationToken cancellationToken) => sender.Send(query, cancellationToken);

    [EndpointSummary("Get audit event detail")]
    [EndpointDescription("Returns scoped, field-filtered historical evidence. " +
        "Missing and inaccessible events both return 404. " +
        "Global events are Owner-only. Historical actor access does not authorize the reader. " +
        "Local access values require current access-read permissions. isActorAccessRedacted distinguishes withheld role/capability values from empty snapshots.")]
    public static Task<AuditDetail> Detail(
        Guid eventId,
        ISender sender,
        CancellationToken cancellationToken) => sender.Send(new GetAuditDetailQuery(eventId), cancellationToken);

    [EndpointSummary("Search audit actors")]
    [EndpointDescription("Lists current actor directory names, " +
        "including inactive accounts, only where authorized audit evidence exists in the selected time/Property range. " +
        "Does not require account administration. Default limit 20, maximum 50.")]
    public static Task<AuditPage<AuditActorItem>> Actors(
        [AsParameters] GetAuditActorsQuery query,
        ISender sender,
        CancellationToken cancellationToken) => sender.Send(query, cancellationToken);

    [EndpointSummary("Get audit filter metadata")]
    [EndpointDescription("Returns static current producer codes without counts, user directories or audit-table aggregation. " +
        "Historical codes missing from metadata remain searchable and displayable.")]
    public static Task<AuditFilterOptions> FilterOptions(
        ISender sender,
        CancellationToken cancellationToken) => sender.Send(new GetAuditFilterOptionsQuery(), cancellationToken);
}
