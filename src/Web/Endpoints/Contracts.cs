using AutoMapper;
using BHMS_Backend.Application.Billing.Readings;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Contracts.Commands.ActivateContract;
using BHMS_Backend.Application.Contracts.Commands.AddContractAttachment;
using BHMS_Backend.Application.Contracts.Commands.CancelContract;
using BHMS_Backend.Application.Contracts.Commands.CloseContract;
using BHMS_Backend.Application.Contracts.Commands.ConfirmMoveIn;
using BHMS_Backend.Application.Contracts.Commands.CreateContract;
using BHMS_Backend.Application.Contracts.Commands.RecordDeposit;
using BHMS_Backend.Application.Contracts.Commands.RemoveContractAttachment;
using BHMS_Backend.Application.Contracts.Commands.ReviseContract;
using BHMS_Backend.Application.Contracts.Commands.SaveContractParticipants;
using BHMS_Backend.Application.Contracts.Commands.SubmitContract;
using BHMS_Backend.Application.Contracts.Commands.UpdateContract;
using BHMS_Backend.Application.Contracts.Commands.VoidDeposit;
using BHMS_Backend.Application.Contracts.Queries.GetContract;
using BHMS_Backend.Application.Contracts.Queries.GetContractAttachment;
using BHMS_Backend.Application.Contracts.Queries.SearchContracts;
using BHMS_Backend.Web.Contracts;
using BHMS_Backend.Web.Infrastructure.RateLimiting;
using Microsoft.AspNetCore.Mvc;

namespace BHMS_Backend.Web.Endpoints;

public sealed class Contracts : IEndpointGroup
{
    // A little over the 10 MB file limit, so a larger file is a 400 and a huge one never loads.
    private const long AttachmentRequestLimit = 11 * 1024 * 1024;

    public static string? RoutePrefix => "/api/v1/properties/{propertyId:guid}/contracts";

    public static void Map(RouteGroupBuilder groupBuilder)
    {
        // Responses carry participant data, so no cache may keep them.
        groupBuilder.AddEndpointFilter<NoStoreFilter>();
        groupBuilder
            .MapPost(CreateContract)
            .Produces<ContractCreatedResponse>(StatusCodes.Status201Created)
            .WithIdempotency(Capabilities.ContractManage, propertyScoped: true, required: true);
        groupBuilder
            .MapPost(SearchContracts, "/search")
            .Produces<PageResponse<ContractSummaryResponse>>(StatusCodes.Status200OK);
        groupBuilder
            .MapGet(GetContract, "/{contractId:guid}")
            .Produces<ContractResponse>(StatusCodes.Status200OK);
        groupBuilder
            .MapPut(UpdateContract, "/{contractId:guid}")
            .Produces<ContractUpdatedResponse>(StatusCodes.Status200OK);
        groupBuilder
            .MapPut(SaveContractParticipants, "/{contractId:guid}/participants")
            .Produces<ContractUpdatedResponse>(StatusCodes.Status200OK);
        groupBuilder
            .MapPost(RecordDeposit, "/{contractId:guid}/deposits")
            .Produces<DepositRecordedResponse>(StatusCodes.Status201Created)
            .WithIdempotency(Capabilities.DepositRecord, propertyScoped: true, required: true);
        groupBuilder
            .MapPost(VoidDeposit, "/{contractId:guid}/deposits/{depositId:guid}/void")
            .Produces<DepositRecordedResponse>(StatusCodes.Status200OK);
        groupBuilder
            .MapPost(ActivateContract, "/{contractId:guid}/activate")
            .Produces<ContractUpdatedResponse>(StatusCodes.Status200OK);
        groupBuilder
            .MapPost(ConfirmMoveIn, "/{contractId:guid}/move-in")
            .Produces<ContractUpdatedResponse>(StatusCodes.Status200OK);
        groupBuilder
            .MapPost(CancelContract, "/{contractId:guid}/cancel")
            .Produces<ContractUpdatedResponse>(StatusCodes.Status200OK);
        groupBuilder
            .MapPost(CloseContract, "/{contractId:guid}/close")
            .Produces<ContractUpdatedResponse>(StatusCodes.Status200OK);
        groupBuilder
            .MapPost(AddContractAttachment, "/{contractId:guid}/attachments")
            .Produces<ContractAttachmentResponse>(StatusCodes.Status201Created)
            .WithRateLimit(RateLimitPolicies.Upload)
            .WithMetadata(new RequestSizeLimitAttribute(AttachmentRequestLimit));
        groupBuilder
            .MapDelete(
                RemoveContractAttachment,
                "/{contractId:guid}/attachments/{attachmentId:guid}"
            )
            .Produces<ContractAttachmentResponse>(StatusCodes.Status200OK);
        groupBuilder
            .MapGet(GetContractAttachment, "/{contractId:guid}/attachments/{attachmentId:guid}")
            .Produces(StatusCodes.Status200OK);
        groupBuilder
            .MapPost(SubmitContract, "/{contractId:guid}/submit")
            .Produces<ContractUpdatedResponse>(StatusCodes.Status200OK);
        groupBuilder
            .MapPost(ReviseContract, "/{contractId:guid}/revise")
            .Produces<ContractUpdatedResponse>(StatusCodes.Status200OK);
    }

    [EndpointSummary("Create Contract draft")]
    [EndpointDescription(
        "Start a Contract draft for a Room of the selected Property. Requires contextual contract.manage. The Idempotency-Key header is required. The system generates the code (HD-<property code>-<number>) and returns it with the id and version. Required: roomId, startDate and primaryContractHolderTenantId, who must be an active Tenant linked to this Property with a phone or an email. A missing rentAmount copies the Room's current price; the Contract then keeps its own snapshot. The Room must not be inactive. A draft does not reserve the Room."
    )]
    public static async Task<IResult> CreateContract(
        Guid propertyId,
        [FromBody] CreateContractRequest request,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new CreateContractCommand(
                propertyId,
                request.RoomId,
                request.StartDate,
                request.PrimaryContractHolderTenantId,
                request.PlannedEndDate,
                request.RentAmount,
                request.BillingDay,
                request.ChargeStartBasis,
                request.AgreedDepositAmount,
                request.TextTerms,
                request.Note
            ),
            cancellationToken
        );
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Created(
                $"/api/v1/properties/{propertyId:D}/contracts/{result.Value.Id:D}",
                mapper.Map<ContractCreatedResponse>(result.Value)
            );
    }

    [EndpointSummary("Search Contracts")]
    [EndpointDescription(
        "List Contracts of the selected Property. Requires contextual contract.read; holderName also needs contract.manage. code is a contains match, holderName an accent- and case-insensitive contains match, startFrom and startTo bound the start date. Criteria combine with AND. Scope applies before filters, totalCount and paging. Newest code first; page defaults to 1 and pageSize to 20, at most 100. holderName in the result is null without contract.manage; holderPhone is always shown."
    )]
    public static async Task<IResult> SearchContracts(
        Guid propertyId,
        [FromBody] SearchContractsRequest request,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new SearchContractsQuery(
                propertyId,
                request.Code,
                request.RoomId,
                request.Status,
                request.HolderName,
                request.StartFrom,
                request.StartTo
            )
            {
                Page = request.Page,
                PageSize = request.PageSize,
            },
            cancellationToken
        );
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Ok(mapper.Map<PageResponse<ContractSummaryResponse>>(result.Value));
    }

    [EndpointSummary("Get Contract")]
    [EndpointDescription(
        "Return a Contract of the selected Property. Requires contextual contract.read. The terms, the room, missingTerms (what a submit still needs) and the primary holder's phone are always returned. members is omitted (the key is absent) without contract.manage. A missing Contract and one of another Property return the same 404."
    )]
    public static async Task<IResult> GetContract(
        Guid propertyId,
        Guid contractId,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new GetContractQuery(propertyId, contractId),
            cancellationToken
        );
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Ok(mapper.Map<ContractResponse>(result.Value));
    }

    [EndpointSummary("Update Contract draft")]
    [EndpointDescription(
        "Replace every editable field of a draft. Requires contextual contract.manage. Every member and the current version are required; null clears an optional value. A stale version returns 409 concurrency_conflict; a Contract that is not a draft returns 409 lifecycle_conflict. A change of room needs a Room of this Property that is not inactive. An update that changes nothing returns the unchanged version and writes no audit. Returns only id, code, status and version."
    )]
    public static async Task<IResult> UpdateContract(
        Guid propertyId,
        Guid contractId,
        [FromBody] UpdateContractRequest request,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new UpdateContractCommand(
                propertyId,
                contractId,
                request.RoomId,
                request.StartDate,
                request.PlannedEndDate,
                request.RentAmount,
                request.BillingDay,
                request.ChargeStartBasis,
                request.AgreedDepositAmount,
                request.TextTerms,
                request.Note,
                request.Version
            ),
            cancellationToken
        );
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Ok(mapper.Map<ContractUpdatedResponse>(result.Value));
    }

    [EndpointSummary("Save Contract participants")]
    [EndpointDescription(
        "Replace the members and the plan of initial Occupants of a draft. Requires contextual contract.manage. Every member and the current version are required. primaryContractHolderTenantId is the one holder; coTenantIds are the other members; occupants are the people who will live in the Room and may differ from the members. Every participant must be an active Tenant with an active link at this Property, and the holder needs a phone or an email; otherwise 400 validation_failed names the field. occupants may not exceed the Room capacity. A participant with another stay that overlaps in time returns 409 lifecycle_conflict, naming the Contract when it is at this Property. plannedStartDate defaults to the Contract start date and may not be before it. A stale version returns 409 concurrency_conflict; a Contract that is not a draft returns 409 lifecycle_conflict. A save that changes nothing returns the unchanged version and writes no audit."
    )]
    public static async Task<IResult> SaveContractParticipants(
        Guid propertyId,
        Guid contractId,
        [FromBody] SaveContractParticipantsRequest request,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new SaveContractParticipantsCommand(
                propertyId,
                contractId,
                request.PrimaryContractHolderTenantId,
                request.CoTenantIds,
                request
                    .Occupants.Select(occupant => new OccupantInput(
                        occupant.TenantId,
                        occupant.PlannedStartDate
                    ))
                    .ToList(),
                request.Version
            ),
            cancellationToken
        );
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Ok(mapper.Map<ContractUpdatedResponse>(result.Value));
    }

    [EndpointSummary("Record Contract deposit")]
    [EndpointDescription(
        "Record the deposit actually collected for a draft or pending_signature Contract. Requires contextual deposit.record, so a Cashier can record it. The Idempotency-Key header is required. amount must equal the agreed deposit exactly (a partial or excess amount returns 400 validation_failed on Amount); a Contract whose agreed deposit is zero or unset returns 409 lifecycle_conflict. collectedOn may not be in the future. method is cash or bank_transfer; a bank transfer needs reference, cash may carry a receipt number. A Contract already holding a deposit that is not voided returns 409 duplicate_resource. Recording a deposit locks rent, agreed deposit, Room and participants until it is voided. This is not a Payment and not revenue."
    )]
    public static async Task<IResult> RecordDeposit(
        Guid propertyId,
        Guid contractId,
        [FromBody] RecordDepositRequest request,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new RecordDepositCommand(
                propertyId,
                contractId,
                request.Amount,
                request.CollectedOn,
                request.Method,
                request.Reference
            ),
            cancellationToken
        );
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Created(
                $"/api/v1/properties/{propertyId:D}/contracts/{contractId:D}",
                mapper.Map<DepositRecordedResponse>(result.Value)
            );
    }

    [EndpointSummary("Void Contract deposit")]
    [EndpointDescription(
        "Cancel a deposit that was recorded wrongly. Requires contextual deposit.record and a meaningful reason. Allowed only while the Contract is a draft or pending_signature and the deposit is collected; otherwise 409 lifecycle_conflict. The record stays with its reason, actor and time, and no longer counts as the Contract's deposit, so a new one can be recorded and the locked fields open again. After activation a void is refused."
    )]
    public static async Task<IResult> VoidDeposit(
        Guid propertyId,
        Guid contractId,
        Guid depositId,
        [FromBody] VoidDepositRequest request,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new VoidDepositCommand(propertyId, contractId, depositId, request.Reason),
            cancellationToken
        );
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Ok(mapper.Map<DepositRecordedResponse>(result.Value));
    }

    [EndpointSummary("Sign and activate Contract")]
    [EndpointDescription(
        "Activate a pending_signature Contract in one transaction. Requires contextual contract.manage, the current version and signedOn, the date the paper was signed (not after today and not before the start date); the actor and server time are recorded with it. The deposit becomes held, and the Room and Occupancies change with the Contract or not at all. With moveInDate (not after today, not before the start date) everyone moves in now: Occupancies become active from that day and the Room becomes occupied. Without it the Occupancies stay planned and the Room becomes pending_move_in; confirm later with the move-in route. A move-in records a move_in reading for each active Room Meter of the Room in the same transaction; readings lists one value (meterId, value) for each Meter in the detail handoverMeters; a missing, extra or repeated Meter, a value below the Meter's latest reading, or a date in a finalized period is refused and nothing changes. A Room without Meters takes no readings. Activation needs an available Room, at least one planned Occupant, eligible participants within the Room capacity with no overlapping stay, and, when the agreed deposit is above zero, a collected deposit of that amount. The detail lists what is missing in activationBlockers. A Room held by another Contract, including a race between two activations, returns 409 lifecycle_conflict or 409 concurrency_conflict for the loser. A stale version returns 409 concurrency_conflict."
    )]
    public static async Task<IResult> ActivateContract(
        Guid propertyId,
        Guid contractId,
        [FromBody] ActivateContractRequest request,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new ActivateContractCommand(
                propertyId,
                contractId,
                request.SignedOn,
                request.MoveInDate,
                request.Version,
                Readings(request.Readings)
            ),
            cancellationToken
        );
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Ok(mapper.Map<ContractUpdatedResponse>(result.Value));
    }

    [EndpointSummary("Confirm Contract move-in")]
    [EndpointDescription(
        "Confirm the actual move-in of an active Contract whose Room is pending_move_in. Requires contextual contract.manage, the current version and moveInDate (not after today, not before the start date). Every planned Occupancy becomes active from that day in one act and the Room becomes occupied. Moving in only some Occupants is not supported. A move_in reading is recorded for each active Room Meter of the Room in the same transaction; readings lists one value (meterId, value) for each Meter in the detail handoverMeters; a missing, extra or repeated Meter, a value below the Meter's latest reading, or a date in a finalized period is refused and nothing changes. A Room without Meters takes no readings. A Contract with nothing to move in returns 409 lifecycle_conflict; a stay that now overlaps another returns 409 lifecycle_conflict."
    )]
    public static async Task<IResult> ConfirmMoveIn(
        Guid propertyId,
        Guid contractId,
        [FromBody] ConfirmMoveInRequest request,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new ConfirmMoveInCommand(
                propertyId,
                contractId,
                request.MoveInDate,
                request.Version,
                Readings(request.Readings)
            ),
            cancellationToken
        );
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Ok(mapper.Map<ContractUpdatedResponse>(result.Value));
    }

    [EndpointSummary("Cancel Contract")]
    [EndpointDescription(
        "Cancel a draft or pending_signature Contract with a reason. Requires contextual contract.manage and the current version. The Room is not touched, and the planned Occupancies are cancelled. A deposit that is not voided blocks it with 409 lifecycle_conflict: void the deposit first. An active Contract cannot be cancelled and returns 409 lifecycle_conflict; close it instead. The Contract stays for lookup with its reason, actor and time."
    )]
    public static async Task<IResult> CancelContract(
        Guid propertyId,
        Guid contractId,
        [FromBody] CancelContractRequest request,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new CancelContractCommand(propertyId, contractId, request.Reason, request.Version),
            cancellationToken
        );
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Ok(mapper.Map<ContractUpdatedResponse>(result.Value));
    }

    [EndpointSummary("Close Contract")]
    [EndpointDescription(
        "Administratively close an active Contract. Requires contextual contract.manage, the current version, a reason, actualEndDate and roomTarget. actualEndDate is the first day the Occupants are no longer there: not after today, not before the start date and not before the move-in; the move-in day itself is allowed. Active Occupancies become ended on that day; planned ones become cancelled, so closing a Contract nobody moved into creates no stay. roomTarget is available, or inactive only when the Occupants had moved in (the Room is occupied); otherwise 400 validation_failed on RoomTarget. The held deposit stays held and is never refunded or deducted here, and no Debt is read or changed. When the Occupants had moved in, a move_out reading is recorded for every active Meter covering the Room, master Meters included; readings lists one value (meterId, value) for each Meter in the detail handoverMeters; a missing, extra or repeated Meter, a value below the Meter's latest reading, or a date in a finalized period is refused and nothing changes. A Room without Meters takes no readings. Everything commits together or not at all. A Contract that is not active returns 409 lifecycle_conflict."
    )]
    public static async Task<IResult> CloseContract(
        Guid propertyId,
        Guid contractId,
        [FromBody] CloseContractRequest request,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new CloseContractCommand(
                propertyId,
                contractId,
                request.ActualEndDate,
                request.RoomTarget,
                request.Reason,
                request.Version,
                Readings(request.Readings)
            ),
            cancellationToken
        );
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Ok(mapper.Map<ContractUpdatedResponse>(result.Value));
    }

    [EndpointSummary("Add a Contract file")]
    [EndpointDescription(
        "Add one image or PDF to a Contract; send the bytes as the request body. Requires contextual contract.manage. The type is detected from the first bytes and the client content type is ignored: JPEG, PNG, WebP, GIF, BMP, TIFF, HEIC or PDF, otherwise 400. At most 10 MB; an empty or larger file returns 400. A Contract holds at most 5 files: a sixth returns 409 lifecycle_conflict. Allowed while the Contract is a draft, pending_signature or active; an ended or cancelled Contract returns 409 lifecycle_conflict. The file is private and is never named in the audit. Returns id, contentType, size and uploadedAt."
    )]
    public static async Task<IResult> AddContractAttachment(
        Guid propertyId,
        Guid contractId,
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
            new AddContractAttachmentCommand(propertyId, contractId, content, content.Length),
            cancellationToken
        );
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Created(
                $"/api/v1/properties/{propertyId:D}/contracts/{contractId:D}/attachments/{result.Value.Id:D}",
                mapper.Map<ContractAttachmentResponse>(result.Value)
            );
    }

    [EndpointSummary("Remove a Contract file")]
    [EndpointDescription(
        "Remove one file and delete it from storage. Requires contextual contract.manage. Allowed while the Contract is a draft, pending_signature or active; an ended or cancelled Contract returns 409 lifecycle_conflict. A file that is not this Contract's returns 404."
    )]
    public static async Task<IResult> RemoveContractAttachment(
        Guid propertyId,
        Guid contractId,
        Guid attachmentId,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new RemoveContractAttachmentCommand(propertyId, contractId, attachmentId),
            cancellationToken
        );
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Ok(mapper.Map<ContractAttachmentResponse>(result.Value));
    }

    [EndpointSummary("Download a Contract file")]
    [EndpointDescription(
        "Return one file with the content type the server detected. Requires contextual contract.read. The file is never public and is never cached. A Contract of another Property, a file that is not this Contract's and a missing file return the same 404."
    )]
    public static async Task<IResult> GetContractAttachment(
        Guid propertyId,
        Guid contractId,
        Guid attachmentId,
        ISender sender,
        HttpContext http,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new GetContractAttachmentQuery(propertyId, contractId, attachmentId),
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

    [EndpointSummary("Submit Contract for signature")]
    [EndpointDescription(
        "Move a draft to pending_signature. Requires contextual contract.manage and the current version. billingDay, chargeStartBasis and agreedDepositAmount must be set (zero is a valid deposit); otherwise 400 lists the missing fields. The Room and the primary holder are checked again. A Contract that is not a draft returns 409 lifecycle_conflict."
    )]
    public static async Task<IResult> SubmitContract(
        Guid propertyId,
        Guid contractId,
        [FromBody] ContractVersionRequest request,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new SubmitContractCommand(propertyId, contractId, request.Version),
            cancellationToken
        );
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Ok(mapper.Map<ContractUpdatedResponse>(result.Value));
    }

    [EndpointSummary("Return Contract to draft")]
    [EndpointDescription(
        "Move a pending_signature Contract back to draft so its terms can be corrected. Requires contextual contract.manage and the current version. Any other status returns 409 lifecycle_conflict."
    )]
    public static async Task<IResult> ReviseContract(
        Guid propertyId,
        Guid contractId,
        [FromBody] ContractVersionRequest request,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new ReviseContractCommand(propertyId, contractId, request.Version),
            cancellationToken
        );
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Ok(mapper.Map<ContractUpdatedResponse>(result.Value));
    }

    private static List<HandoverReadingInput>? Readings(
        IReadOnlyList<HandoverReadingRequest>? readings
    ) => readings?.Select(row => new HandoverReadingInput(row.MeterId, row.Value)).ToList();
}
