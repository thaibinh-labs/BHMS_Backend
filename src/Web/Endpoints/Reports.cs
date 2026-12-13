using AutoMapper;
using BHMS_Backend.Application.Reports.Operational.Queries.GetOperationalSummary;
using BHMS_Backend.Application.Reports.Operational.Queries.SearchOperationalContracts;
using BHMS_Backend.Application.Reports.Operational.Queries.SearchOperationalOccupants;
using BHMS_Backend.Application.Reports.Operational.Queries.SearchOperationalRooms;
using BHMS_Backend.Web.Contracts;
using BHMS_Backend.Web.Infrastructure.RateLimiting;
using Microsoft.AspNetCore.Mvc;

namespace BHMS_Backend.Web.Endpoints;

/// <summary>Read-only reports across the Properties the caller can reach.</summary>
public sealed class Reports : IEndpointGroup
{
    public static string? RoutePrefix => "/api/v1/reports";

    public static void Map(RouteGroupBuilder groupBuilder)
    {
        groupBuilder.AddEndpointFilter<NoStoreFilter>();
        groupBuilder
            .MapPost(GetOperationalSummary, "/operational/summary")
            .Produces<OperationalSummaryResponse>(StatusCodes.Status200OK)
            .WithRateLimit(RateLimitPolicies.ReportRead);
        groupBuilder
            .MapPost(SearchOperationalRooms, "/operational/rooms/search")
            .Produces<ReportPageResponse<OperationalRoomRowResponse>>(StatusCodes.Status200OK)
            .WithRateLimit(RateLimitPolicies.ReportRead);
        groupBuilder
            .MapPost(SearchOperationalContracts, "/operational/contracts/search")
            .Produces<ReportPageResponse<OperationalContractRowResponse>>(StatusCodes.Status200OK)
            .WithRateLimit(RateLimitPolicies.ReportRead);
        groupBuilder
            .MapPost(SearchOperationalOccupants, "/operational/occupants/search")
            .Produces<ReportPageResponse<OperationalOccupantRowResponse>>(StatusCodes.Status200OK)
            .WithRateLimit(RateLimitPolicies.ReportRead);
    }

    [EndpointSummary("Get operational summary")]
    [EndpointDescription(
        "Room counts by status, occupancy rate, active Contracts, Contracts ending within 30 days and current Occupants for the selected Properties, with the same figures per Property. Requires report.operational.read. propertyIds is optional: it is intersected with the Properties the caller can read, and an empty or missing list means all of them. Everything is read from one snapshot, stamped generatedAt."
    )]
    public static async Task<IResult> GetOperationalSummary(
        [FromBody] OperationalSummaryRequest request,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new GetOperationalSummaryQuery(request.PropertyIds),
            cancellationToken
        );
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Ok(mapper.Map<OperationalSummaryResponse>(result.Value));
    }

    [EndpointSummary("Search operational Rooms")]
    [EndpointDescription(
        "The Rooms behind the Room figures, ordered by Property code, Room code and id. Filters combine with AND. Requires report.operational.read. pageSize is at most 100."
    )]
    public static async Task<IResult> SearchOperationalRooms(
        [FromBody] SearchOperationalRoomsRequest request,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new SearchOperationalRoomsQuery(
                request.BuildingId,
                request.FloorId,
                request.TypeLabel,
                request.Status
            )
            {
                PropertyIds = request.PropertyIds,
                Page = request.Page,
                PageSize = request.PageSize,
            },
            cancellationToken
        );
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Ok(
                mapper.Map<ReportPageResponse<OperationalRoomRowResponse>>(result.Value)
            );
    }

    [EndpointSummary("Search operational Contracts")]
    [EndpointDescription(
        "The active Contracts behind the Contract figures, soonest planned end date first (none last). endingSoon=true keeps those whose planned end date is from today to 30 days ahead, both inclusive. The holder name appears only where the caller can manage Contracts. Requires report.operational.read."
    )]
    public static async Task<IResult> SearchOperationalContracts(
        [FromBody] SearchOperationalContractsRequest request,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new SearchOperationalContractsQuery(
                request.RoomId,
                request.StartFrom,
                request.StartTo,
                request.EndingSoon
            )
            {
                PropertyIds = request.PropertyIds,
                Page = request.Page,
                PageSize = request.PageSize,
            },
            cancellationToken
        );
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Ok(
                mapper.Map<ReportPageResponse<OperationalContractRowResponse>>(result.Value)
            );
    }

    [EndpointSummary("Search operational Occupants")]
    [EndpointDescription(
        "The active stays behind the Occupant figure, ordered by Property code, Room code and Tenant name. Tenant name and phone appear only where the caller can read Tenants; no document or date of birth is ever returned. Requires report.operational.read."
    )]
    public static async Task<IResult> SearchOperationalOccupants(
        [FromBody] SearchOperationalOccupantsRequest request,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new SearchOperationalOccupantsQuery(request.RoomId)
            {
                PropertyIds = request.PropertyIds,
                Page = request.Page,
                PageSize = request.PageSize,
            },
            cancellationToken
        );
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Ok(
                mapper.Map<ReportPageResponse<OperationalOccupantRowResponse>>(result.Value)
            );
    }
}
