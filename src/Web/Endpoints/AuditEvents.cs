using AutoMapper;
using BHMS_Backend.Application.Audit;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Web.Contracts;
using BHMS_Backend.Web.Infrastructure;

namespace BHMS_Backend.Web.Endpoints;

public sealed class AuditEvents : IEndpointGroup
{
    public static string? RoutePrefix => "/api/v1/audit-events";

    public static void Map(RouteGroupBuilder group)
    {
        Configure(
            group
                .MapGet("", List)
                .Produces<AuditPageResponse<AuditSummaryResponse>>(StatusCodes.Status200OK)
        );
        Configure(
            group
                .MapGet("/{eventId:guid}", Detail)
                .Produces<AuditDetailResponse>(StatusCodes.Status200OK)
        );
        Configure(
            group
                .MapGet("/actors", Actors)
                .Produces<AuditPageResponse<AuditActorResponse>>(StatusCodes.Status200OK)
        );
        Configure(
            group
                .MapGet("/filter-options", FilterOptions)
                .Produces<AuditFilterOptionsResponse>(StatusCodes.Status200OK)
        );

        group.AddEndpointFilter(
            async (context, next) =>
            {
                context.HttpContext.Response.Headers.CacheControl = "private, no-store";

                return await next(context);
            }
        );
    }

    private static void Configure(RouteHandlerBuilder endpoint) =>
        endpoint
            .RequireAuthorization()
            .ProducesProblem(400)
            .ProducesProblem(401)
            .ProducesProblem(403)
            .ProducesProblem(404);

    [EndpointSummary("Search audit history")]
    [EndpointDescription(
        "Applies current audit.read Property scope before exact filters and cursor pagination. "
            + "Defaults to seven days; exact resource/workflow history can span all time. Default limit 50, maximum 100. "
            + "Dates are paired, with an inclusive start and exclusive end. No totals or numbered pages. "
            + "Continuations reuse protected filters; changes require a new search. "
            + "Invalid or stale cursors return 400 validation_failed; no audit access returns 403 and inaccessible Properties return 404."
    )]
    public static async Task<IResult> List(
        [AsParameters] SearchAuditEventsRequest query,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(mapper.Map<GetAuditEventsQuery>(query), cancellationToken);
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Ok(mapper.Map<AuditPageResponse<AuditSummaryResponse>>(result.Value));
    }

    [EndpointSummary("Get audit event detail")]
    [EndpointDescription(
        "Returns scoped, field-filtered historical evidence. "
            + "Missing and inaccessible events both return 404. "
            + "Global events are Owner-only. Historical actor access does not authorize the reader. "
            + "Local access values require current access-read permissions. actorAccessSnapshot.isRedacted distinguishes withheld role/capability values from empty snapshots."
    )]
    public static async Task<IResult> Detail(
        Guid eventId,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(new GetAuditDetailQuery(eventId), cancellationToken);
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Ok(mapper.Map<AuditDetailResponse>(result.Value));
    }

    [EndpointSummary("Search audit actors")]
    [EndpointDescription(
        "Lists current actor directory names, "
            + "including inactive accounts, only where authorized audit evidence exists in the selected time/Property range. "
            + "Does not require account administration. Default limit 20, maximum 50."
    )]
    public static async Task<IResult> Actors(
        [AsParameters] SearchAuditActorsRequest query,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(mapper.Map<GetAuditActorsQuery>(query), cancellationToken);
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Ok(mapper.Map<AuditPageResponse<AuditActorResponse>>(result.Value));
    }

    [EndpointSummary("Get audit filter metadata")]
    [EndpointDescription(
        "Returns static current producer codes without counts, user directories or audit-table aggregation. "
            + "Historical codes missing from metadata remain searchable and displayable."
    )]
    public static async Task<IResult> FilterOptions(
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(new GetAuditFilterOptionsQuery(), cancellationToken);
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Ok(mapper.Map<AuditFilterOptionsResponse>(result.Value));
    }
}
