using AutoMapper;
using BHMS_Backend.Application.Billing.Readings.Commands.CorrectMeterReading;
using BHMS_Backend.Application.Billing.Readings.Queries.SearchMeterReadings;
using BHMS_Backend.Web.Contracts;
using Microsoft.AspNetCore.Mvc;

namespace BHMS_Backend.Web.Endpoints;

public sealed class MeterReadings : IEndpointGroup
{
    public static string? RoutePrefix => "/api/v1/properties/{propertyId:guid}/meter-readings";

    public static void Map(RouteGroupBuilder groupBuilder)
    {
        groupBuilder
            .MapPost(SearchMeterReadings, "/search")
            .Produces<PageResponse<MeterReadingRowResponse>>(StatusCodes.Status200OK);
        groupBuilder
            .MapPost(CorrectMeterReading, "/{meterReadingId:guid}/correct")
            .Produces<MeterReadingRowResponse>(StatusCodes.Status201Created);
    }

    [EndpointSummary("Search meter readings")]
    [EndpointDescription(
        "List the readings of the selected Property's Meters, newest reading date first, superseded ones included. Requires contextual billing.read. Filter by meterId, billingPeriodId, context and status; criteria combine with AND. Scope applies before filters, totalCount and paging. page defaults to 1 and pageSize to 20, at most 100."
    )]
    public static async Task<IResult> SearchMeterReadings(
        Guid propertyId,
        [FromBody] SearchMeterReadingsRequest request,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new SearchMeterReadingsQuery(
                propertyId,
                request.MeterId,
                request.BillingPeriodId,
                request.Context,
                request.Status
            )
            {
                Page = request.Page,
                PageSize = request.PageSize,
            },
            cancellationToken
        );
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Ok(mapper.Map<PageResponse<MeterReadingRowResponse>>(result.Value));
    }

    [EndpointSummary("Correct meter reading")]
    [EndpointDescription(
        "Correct an official periodic reading of an open period with a new date, value and reason. Requires contextual billing.manage. The old reading stays, superseded, and names its correction; the new reading is returned. The new reading stays in the period's reading window, is not in the future, and fits between the Meter's neighbouring official readings. Any other reading, or a finalized period, returns 409 lifecycle_conflict."
    )]
    public static async Task<IResult> CorrectMeterReading(
        Guid propertyId,
        Guid meterReadingId,
        [FromBody] CorrectMeterReadingRequest request,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new CorrectMeterReadingCommand(
                propertyId,
                meterReadingId,
                request.ReadingDate,
                request.Value,
                request.Reason
            ),
            cancellationToken
        );
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Created(
                $"/api/v1/properties/{propertyId:D}/meter-readings/{result.Value.Id:D}",
                mapper.Map<MeterReadingRowResponse>(result.Value)
            );
    }
}
