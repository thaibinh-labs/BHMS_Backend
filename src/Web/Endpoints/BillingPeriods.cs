using AutoMapper;
using BHMS_Backend.Application.Billing.Charges.Commands.CorrectServiceUsage;
using BHMS_Backend.Application.Billing.Charges.Commands.FinalizeBillingPeriod;
using BHMS_Backend.Application.Billing.Charges.Commands.FinalizeContractCharges;
using BHMS_Backend.Application.Billing.Charges.Commands.RecordServiceUsage;
using BHMS_Backend.Application.Billing.Charges.Queries.GetPeriodCharges;
using BHMS_Backend.Application.Billing.Periods.Commands.OpenBillingPeriod;
using BHMS_Backend.Application.Billing.Periods.Queries.GetReadingSheet;
using BHMS_Backend.Application.Billing.Periods.Queries.ListBillingPeriods;
using BHMS_Backend.Application.Billing.Readings.Commands.RecordPeriodicReadings;
using BHMS_Backend.Application.Common.Pagination;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Web.Contracts;
using Microsoft.AspNetCore.Mvc;

namespace BHMS_Backend.Web.Endpoints;

public sealed class BillingPeriods : IEndpointGroup
{
    public static string? RoutePrefix => "/api/v1/properties/{propertyId:guid}/billing-periods";

    public static void Map(RouteGroupBuilder groupBuilder)
    {
        groupBuilder
            .MapPost(OpenBillingPeriod)
            .Produces<BillingPeriodResponse>(StatusCodes.Status201Created)
            .WithIdempotency(Capabilities.BillingManage, propertyScoped: true, required: true);
        groupBuilder
            .MapGet(ListBillingPeriods)
            .Produces<PageResponse<BillingPeriodResponse>>(StatusCodes.Status200OK);
        groupBuilder
            .MapGet(GetReadingSheet, "/{billingPeriodId:guid}/reading-sheet")
            .Produces<ReadingSheetResponse>(StatusCodes.Status200OK);
        groupBuilder
            .MapPost(RecordPeriodicReadings, "/{billingPeriodId:guid}/readings")
            .Produces<PeriodicReadingsResultResponse>(StatusCodes.Status200OK);
        groupBuilder
            .MapPost(RecordServiceUsage, "/{billingPeriodId:guid}/usages")
            .Produces<ServiceUsageResponse>(StatusCodes.Status201Created);
        groupBuilder
            .MapPost(
                CorrectServiceUsage,
                "/{billingPeriodId:guid}/usages/{serviceUsageId:guid}/correct"
            )
            .Produces<ServiceUsageResponse>(StatusCodes.Status201Created);
        groupBuilder
            .MapGet(GetPeriodCharges, "/{billingPeriodId:guid}/charges")
            .Produces<PeriodChargesResponse>(StatusCodes.Status200OK);
        groupBuilder
            .MapPost(FinalizeBillingPeriod, "/{billingPeriodId:guid}/finalize")
            .Produces<PeriodChargesResponse>(StatusCodes.Status200OK);
        groupBuilder
            .MapPost(
                FinalizeContractCharges,
                "/{billingPeriodId:guid}/contracts/{contractId:guid}/finalize"
            )
            .Produces<PeriodChargesResponse>(StatusCodes.Status200OK);
    }

    [EndpointSummary("Finalize billing period")]
    [EndpointDescription(
        "Finalize an open period: every remaining Contract's arrears charges are stored with their breakdown and the period is locked, in one transaction. Requires contextual billing.manage and the period version. Allowed only after the period's last day, once every earlier period is finalized and no charge is blocked; otherwise 409 lifecycle_conflict and nothing changes. Contracts finalized on their own are not charged again. Returns the period charges."
    )]
    public static async Task<IResult> FinalizeBillingPeriod(
        Guid propertyId,
        Guid billingPeriodId,
        [FromBody] ContractVersionRequest request,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new FinalizeBillingPeriodCommand(propertyId, billingPeriodId, request.Version),
            cancellationToken
        );
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Ok(mapper.Map<PeriodChargesResponse>(result.Value));
    }

    [EndpointSummary("Finalize Contract charges")]
    [EndpointDescription(
        "Finalize the arrears charges of a Contract that ended in or before an open period, before the whole period, so its settlement can be invoiced at once. Requires contextual billing.manage. Every earlier period must be finalized and none of its charges blocked; otherwise 409 lifecycle_conflict. Returns the period charges."
    )]
    public static async Task<IResult> FinalizeContractCharges(
        Guid propertyId,
        Guid billingPeriodId,
        Guid contractId,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new FinalizeContractChargesCommand(propertyId, billingPeriodId, contractId),
            cancellationToken
        );
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Ok(mapper.Map<PeriodChargesResponse>(result.Value));
    }

    [EndpointSummary("Record service usage")]
    [EndpointDescription(
        "Record the quantity a Contract used of a quantity service (category other) in an open period. Requires contextual billing.manage. One official record per Contract, service and period; a second one returns 409 duplicate_resource, so correct it instead. A missing usage counts as zero."
    )]
    public static async Task<IResult> RecordServiceUsage(
        Guid propertyId,
        Guid billingPeriodId,
        [FromBody] RecordServiceUsageRequest request,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new RecordServiceUsageCommand(
                propertyId,
                billingPeriodId,
                request.ContractId,
                request.ServiceId,
                request.Quantity
            ),
            cancellationToken
        );
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Created(
                $"/api/v1/properties/{propertyId:D}/billing-periods/{billingPeriodId:D}/charges",
                mapper.Map<ServiceUsageResponse>(result.Value)
            );
    }

    [EndpointSummary("Correct service usage")]
    [EndpointDescription(
        "Replace an official usage of an open period with a new quantity and a reason. Requires contextual billing.manage. The old record stays, superseded. Any other usage, or a finalized period, returns 409 lifecycle_conflict."
    )]
    public static async Task<IResult> CorrectServiceUsage(
        Guid propertyId,
        Guid billingPeriodId,
        Guid serviceUsageId,
        [FromBody] CorrectServiceUsageRequest request,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new CorrectServiceUsageCommand(
                propertyId,
                billingPeriodId,
                serviceUsageId,
                request.Quantity,
                request.Reason
            ),
            cancellationToken
        );
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Created(
                $"/api/v1/properties/{propertyId:D}/billing-periods/{billingPeriodId:D}/charges",
                mapper.Map<ServiceUsageResponse>(result.Value)
            );
    }

    [EndpointSummary("Get period charges")]
    [EndpointDescription(
        "Return the arrears charges of every active or ended Contract of a period, each with its breakdown and what still blocks it (no_version, no_meter, missing_reading). Requires contextual billing.read. Open Contracts are computed now with the calculator finalization uses; finalized ones show their stored charges. Prepaid series are billed with the rent and are not listed. blockerCount and total sum the Contracts."
    )]
    public static async Task<IResult> GetPeriodCharges(
        Guid propertyId,
        Guid billingPeriodId,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new GetPeriodChargesQuery(propertyId, billingPeriodId),
            cancellationToken
        );
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Ok(mapper.Map<PeriodChargesResponse>(result.Value));
    }

    [EndpointSummary("Open billing period")]
    [EndpointDescription(
        "Open the next billing period of the selected Property. Requires contextual billing.manage. The Idempotency-Key header is required. The first period needs startDate (any day that has arrived, so it may start mid-month); every later period is the next calendar month and takes no startDate (or exactly its first day). A period opens only once its first day has arrived, otherwise 409 lifecycle_conflict. A period runs to the end of its month and its code is YYYY-MM."
    )]
    public static async Task<IResult> OpenBillingPeriod(
        Guid propertyId,
        [FromBody] OpenBillingPeriodRequest request,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new OpenBillingPeriodCommand(propertyId, request.StartDate),
            cancellationToken
        );
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Created(
                $"/api/v1/properties/{propertyId:D}/billing-periods/{result.Value.Id:D}/reading-sheet",
                mapper.Map<BillingPeriodResponse>(result.Value)
            );
    }

    [EndpointSummary("List billing periods")]
    [EndpointDescription(
        "List the billing periods of the selected Property, newest first. Requires contextual billing.read. Each period carries its periodic reading window (five days either side of its end). page defaults to 1 and pageSize to 20, at most 100."
    )]
    public static async Task<IResult> ListBillingPeriods(
        Guid propertyId,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken,
        [FromQuery] int page = PaginationDefaults.Page,
        [FromQuery] int pageSize = PaginationDefaults.PageSize
    )
    {
        var result = await sender.Send(
            new ListBillingPeriodsQuery(propertyId) { Page = page, PageSize = pageSize },
            cancellationToken
        );
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Ok(mapper.Map<PageResponse<BillingPeriodResponse>>(result.Value));
    }

    [EndpointSummary("Get reading sheet")]
    [EndpointDescription(
        "Return one row per active Meter of the selected Property for a period, ordered by Meter code. Requires contextual billing.read. required marks the Meters of a Room where a Contract still there at the period end uses metered_room for that utility; missingCount counts required rows without a reading. Each row shows the previous official reading, this period's reading if any, and the consumption between them."
    )]
    public static async Task<IResult> GetReadingSheet(
        Guid propertyId,
        Guid billingPeriodId,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new GetReadingSheetQuery(propertyId, billingPeriodId),
            cancellationToken
        );
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Ok(mapper.Map<ReadingSheetResponse>(result.Value));
    }

    [EndpointSummary("Record periodic readings")]
    [EndpointDescription(
        "Record the periodic readings of an open period in bulk, 1 to 500 rows. Requires contextual billing.manage. Valid rows are saved together and returned in recorded; each invalid row is returned in rejected with its meterId, a stable reason (meter_not_found, meter_not_active, meter_not_in_period for a Meter installed after the period end, repeated_in_request, already_recorded, date_invalid, value_invalid) and a message, and never blocks the others. A reading is dated in the period's reading window and not in the future, and is not below the previous official reading of its Meter. A finalized period returns 409 lifecycle_conflict."
    )]
    public static async Task<IResult> RecordPeriodicReadings(
        Guid propertyId,
        Guid billingPeriodId,
        [FromBody] RecordPeriodicReadingsRequest request,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new RecordPeriodicReadingsCommand(
                propertyId,
                billingPeriodId,
                request
                    .Readings.Select(row => new PeriodicReadingInput(
                        row.MeterId,
                        row.ReadingDate,
                        row.Value
                    ))
                    .ToList()
            ),
            cancellationToken
        );
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Ok(mapper.Map<PeriodicReadingsResultResponse>(result.Value));
    }
}
