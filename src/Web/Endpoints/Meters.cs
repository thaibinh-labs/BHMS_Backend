using AutoMapper;
using BHMS_Backend.Application.Billing.Meters.Commands.CreateMeter;
using BHMS_Backend.Application.Billing.Meters.Commands.ReplaceMeter;
using BHMS_Backend.Application.Billing.Meters.Commands.SetMeterStatus;
using BHMS_Backend.Application.Billing.Meters.Commands.UpdateMeter;
using BHMS_Backend.Application.Billing.Meters.Queries.GetMeter;
using BHMS_Backend.Application.Billing.Meters.Queries.SearchMeters;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Web.Contracts;
using Microsoft.AspNetCore.Mvc;

namespace BHMS_Backend.Web.Endpoints;

public sealed class Meters : IEndpointGroup
{
    public static string? RoutePrefix => "/api/v1/properties/{propertyId:guid}/meters";

    public static void Map(RouteGroupBuilder groupBuilder)
    {
        groupBuilder
            .MapPost(CreateMeter)
            .Produces<MeterChangedResponse>(StatusCodes.Status201Created)
            .WithIdempotency(Capabilities.BillingManage, propertyScoped: true, required: true);
        groupBuilder
            .MapPost(SearchMeters, "/search")
            .Produces<PageResponse<MeterSummaryResponse>>(StatusCodes.Status200OK);
        groupBuilder
            .MapGet(GetMeter, "/{meterId:guid}")
            .Produces<MeterResponse>(StatusCodes.Status200OK);
        groupBuilder
            .MapPut(UpdateMeter, "/{meterId:guid}")
            .Produces<MeterChangedResponse>(StatusCodes.Status200OK);
        groupBuilder
            .MapPut(SetMeterStatus, "/{meterId:guid}/status")
            .Produces<MeterChangedResponse>(StatusCodes.Status200OK);
        groupBuilder
            .MapPost(ReplaceMeter, "/{meterId:guid}/replace")
            .Produces<MeterChangedResponse>(StatusCodes.Status201Created);
    }

    [EndpointSummary("Create Meter")]
    [EndpointDescription(
        "Create an active electricity or water Meter of the selected Property with its initial reading. Requires contextual billing.manage. The Idempotency-Key header is required. kind is room (exactly one Room) or master (at least two different Rooms); every Room must belong to this Property. A Room has at most one active Room Meter and one active master Meter per utility. The unit follows the utility: kwh for electricity, m3 for water. The initial reading date cannot be in the future. Coverage never changes after creation."
    )]
    public static async Task<IResult> CreateMeter(
        Guid propertyId,
        [FromBody] CreateMeterRequest request,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new CreateMeterCommand(
                propertyId,
                request.Code,
                request.Utility,
                request.Kind,
                request.RoomIds,
                request.InitialReadingDate,
                request.InitialReadingValue,
                request.Serial,
                request.Note
            ),
            cancellationToken
        );
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Created(
                $"/api/v1/properties/{propertyId:D}/meters/{result.Value.Id:D}",
                mapper.Map<MeterChangedResponse>(result.Value)
            );
    }

    [EndpointSummary("Search Meters")]
    [EndpointDescription(
        "List Meters of the selected Property. Requires contextual billing.read. code and serial are case-insensitive contains matches; roomId selects Meters covering that Room; utility and status are exact. Criteria combine with AND. Scope applies before filters, totalCount and paging. Ordered by code; page defaults to 1 and pageSize to 20, at most 100. Each row carries its Rooms and its latest official reading."
    )]
    public static async Task<IResult> SearchMeters(
        Guid propertyId,
        [FromBody] SearchMetersRequest request,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new SearchMetersQuery(
                propertyId,
                request.Code,
                request.Serial,
                request.RoomId,
                request.Utility,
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
            : TypedResults.Ok(mapper.Map<PageResponse<MeterSummaryResponse>>(result.Value));
    }

    [EndpointSummary("Get Meter")]
    [EndpointDescription(
        "Return a Meter of the selected Property with its Rooms, every reading oldest first, and the Meter it replaced and the one that replaced it. Requires contextual billing.read. A missing Meter and one of another Property return the same 404."
    )]
    public static async Task<IResult> GetMeter(
        Guid propertyId,
        Guid meterId,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(new GetMeterQuery(propertyId, meterId), cancellationToken);
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Ok(mapper.Map<MeterResponse>(result.Value));
    }

    [EndpointSummary("Update Meter")]
    [EndpointDescription(
        "Change the code, serial and note of a Meter. Requires contextual billing.manage and the current version. Utility, kind and coverage never change. A serial is unique among active Meters of the Property. An unchanged request returns the same version and records no audit."
    )]
    public static async Task<IResult> UpdateMeter(
        Guid propertyId,
        Guid meterId,
        [FromBody] UpdateMeterRequest request,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new UpdateMeterCommand(
                propertyId,
                meterId,
                request.Code,
                request.Serial,
                request.Note,
                request.Version
            ),
            cancellationToken
        );
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Ok(mapper.Map<MeterChangedResponse>(result.Value));
    }

    [EndpointSummary("Set Meter status")]
    [EndpointDescription(
        "Stop (isActive=false) or resume (isActive=true) using a Meter, with a reason. Requires contextual billing.manage and the current version. A replaced Meter never changes. Resuming is refused with 409 lifecycle_conflict when a covered Room has meanwhile got another active Meter of the same kind and utility. Asking for the current state returns it unchanged."
    )]
    public static async Task<IResult> SetMeterStatus(
        Guid propertyId,
        Guid meterId,
        [FromBody] MeterStatusRequest request,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new SetMeterStatusCommand(
                propertyId,
                meterId,
                request.IsActive,
                request.Reason,
                request.Version
            ),
            cancellationToken
        );
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Ok(mapper.Map<MeterChangedResponse>(result.Value));
    }

    [EndpointSummary("Replace Meter")]
    [EndpointDescription(
        "Replace an active Meter on one day, with a reason. Requires contextual billing.manage and the old Meter's current version. The old Meter gets a replacement_out reading (finalReadingValue, not below its latest reading) and becomes replaced; a new Meter with the given code, the same utility, kind and Rooms starts with a replacement_in reading (initialReadingValue). The date is not in the future and not before the latest reading. Returns the new Meter."
    )]
    public static async Task<IResult> ReplaceMeter(
        Guid propertyId,
        Guid meterId,
        [FromBody] ReplaceMeterRequest request,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new ReplaceMeterCommand(
                propertyId,
                meterId,
                request.Code,
                request.ReplacementDate,
                request.FinalReadingValue,
                request.InitialReadingValue,
                request.Reason,
                request.Version,
                request.Serial,
                request.Note
            ),
            cancellationToken
        );
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Created(
                $"/api/v1/properties/{propertyId:D}/meters/{result.Value.Id:D}",
                mapper.Map<MeterChangedResponse>(result.Value)
            );
    }
}
