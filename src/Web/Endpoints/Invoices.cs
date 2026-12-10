using AutoMapper;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Invoices.Commands.AdjustInvoice;
using BHMS_Backend.Application.Invoices.Commands.CancelInvoiceDraft;
using BHMS_Backend.Application.Invoices.Commands.CancelIssuedInvoice;
using BHMS_Backend.Application.Invoices.Commands.CreateSettlementInvoice;
using BHMS_Backend.Application.Invoices.Commands.GenerateInvoiceDrafts;
using BHMS_Backend.Application.Invoices.Commands.IssueInvoice;
using BHMS_Backend.Application.Invoices.Commands.SaveInvoiceDraft;
using BHMS_Backend.Application.Invoices.Queries.GetInvoice;
using BHMS_Backend.Application.Invoices.Queries.SearchInvoices;
using BHMS_Backend.Web.Contracts;
using Microsoft.AspNetCore.Mvc;

namespace BHMS_Backend.Web.Endpoints;

public sealed class Invoices : IEndpointGroup
{
    public static string? RoutePrefix => "/api/v1/properties/{propertyId:guid}/invoices";

    public static void Map(RouteGroupBuilder groupBuilder)
    {
        groupBuilder
            .MapPost(GenerateInvoiceDrafts, "/drafts")
            .Produces<InvoiceDraftsResponse>(StatusCodes.Status200OK)
            .WithIdempotency(Capabilities.InvoiceManage, propertyScoped: true, required: true);
        groupBuilder
            .MapPost(CreateSettlementInvoice, "/settlement")
            .Produces<InvoiceSettlementResponse>(StatusCodes.Status200OK)
            .WithIdempotency(Capabilities.InvoiceManage, propertyScoped: true, required: true);
        groupBuilder
            .MapPost(SearchInvoices, "/search")
            .Produces<PageResponse<InvoiceSummaryResponse>>(StatusCodes.Status200OK);
        groupBuilder
            .MapGet(GetInvoice, "/{invoiceId:guid}")
            .Produces<InvoiceResponse>(StatusCodes.Status200OK);
        groupBuilder
            .MapPut(SaveInvoiceDraft, "/{invoiceId:guid}")
            .Produces<InvoiceChangedResponse>(StatusCodes.Status200OK);
        groupBuilder
            .MapPost(IssueInvoice, "/{invoiceId:guid}/issue")
            .Produces<InvoiceChangedResponse>(StatusCodes.Status200OK);
        groupBuilder
            .MapPost(CancelInvoiceDraft, "/{invoiceId:guid}/cancel")
            .Produces<InvoiceChangedResponse>(StatusCodes.Status200OK);
        groupBuilder
            .MapPost(AdjustInvoice, "/{invoiceId:guid}/adjustments")
            .Produces<InvoiceChangedResponse>(StatusCodes.Status200OK);
        groupBuilder
            .MapPost(CancelIssuedInvoice, "/{invoiceId:guid}/cancel-issued")
            .Produces<InvoiceChangedResponse>(StatusCodes.Status200OK);
    }

    [EndpointSummary("Generate invoice drafts")]
    [EndpointDescription(
        "Create the base invoice draft of a calendar month (YYYY-MM) for each listed active Contract: the rent and prepaid fees of the month, earlier unbilled months, and finalized arrears charges not yet invoiced. Requires contextual invoice.manage. The Idempotency-Key header is required. The month may be at most the calendar month after today. A Contract that cannot be invoiced is reported in its result entry and does not stop the others."
    )]
    public static async Task<IResult> GenerateInvoiceDrafts(
        Guid propertyId,
        [FromBody] GenerateInvoiceDraftsRequest request,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new GenerateInvoiceDraftsCommand(propertyId, request.Month, request.ContractIds),
            cancellationToken
        );
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Ok(mapper.Map<InvoiceDraftsResponse>(result.Value));
    }

    [EndpointSummary("Search invoices")]
    [EndpointDescription(
        "Search invoices of the selected Property by code, Room code, Contract, recipient, month, status and due date range. Requires contextual invoice.read."
    )]
    public static async Task<IResult> SearchInvoices(
        Guid propertyId,
        [FromBody] SearchInvoicesRequest request,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new SearchInvoicesQuery(
                propertyId,
                request.Code,
                request.RoomCode,
                request.ContractId,
                request.Recipient,
                request.Month,
                request.Status,
                request.DueFrom,
                request.DueTo
            )
            {
                Page = request.Page,
                PageSize = request.PageSize,
            },
            cancellationToken
        );
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Ok(mapper.Map<PageResponse<InvoiceSummaryResponse>>(result.Value));
    }

    [EndpointSummary("Get invoice")]
    [EndpointDescription(
        "Get an invoice with its lines. A draft also lists earlier months whose charges are not final yet. Requires contextual invoice.read."
    )]
    public static async Task<IResult> GetInvoice(
        Guid propertyId,
        Guid invoiceId,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new GetInvoiceQuery(propertyId, invoiceId),
            cancellationToken
        );
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Ok(mapper.Map<InvoiceResponse>(result.Value));
    }

    [EndpointSummary("Save invoice draft")]
    [EndpointDescription(
        "Save the due date, the note and the complete list of manual lines of a draft; the list replaces the previous manual lines. Requires contextual invoice.manage and the current version. A discount may not make the total negative. Only a draft can be saved; otherwise 409 lifecycle_conflict."
    )]
    public static async Task<IResult> SaveInvoiceDraft(
        Guid propertyId,
        Guid invoiceId,
        [FromBody] SaveInvoiceDraftRequest request,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new SaveInvoiceDraftCommand(
                propertyId,
                invoiceId,
                request.DueDate,
                request.Note,
                [
                    .. request.Lines.Select(line => new ManualInvoiceLineInput(
                        line.Kind,
                        line.Description,
                        line.Amount,
                        line.Reason
                    )),
                ],
                request.Version
            ),
            cancellationToken
        );
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Ok(mapper.Map<InvoiceChangedResponse>(result.Value));
    }

    [EndpointSummary("Issue invoice")]
    [EndpointDescription(
        "Issue a draft: it gets the next invoice code of the Property and today as its issue date, and from then on cannot be edited. Requires contextual invoice.manage and the current version. The total must be above zero, the due date not before today, and the prepaid prices must be those the draft was made with; otherwise 409 lifecycle_conflict or 400."
    )]
    public static async Task<IResult> IssueInvoice(
        Guid propertyId,
        Guid invoiceId,
        [FromBody] ContractVersionRequest request,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new IssueInvoiceCommand(propertyId, invoiceId, request.Version),
            cancellationToken
        );
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Ok(mapper.Map<InvoiceChangedResponse>(result.Value));
    }

    [EndpointSummary("Cancel invoice draft")]
    [EndpointDescription(
        "Cancel a draft with a reason; its sources become available to another draft. Requires contextual invoice.manage and the current version. An issued invoice cannot be cancelled here."
    )]
    public static async Task<IResult> CancelInvoiceDraft(
        Guid propertyId,
        Guid invoiceId,
        [FromBody] CancelInvoiceDraftRequest request,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new CancelInvoiceDraftCommand(propertyId, invoiceId, request.Reason, request.Version),
            cancellationToken
        );
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Ok(mapper.Map<InvoiceChangedResponse>(result.Value));
    }

    [EndpointSummary("Adjust issued invoice")]
    [EndpointDescription(
        "Raise (positive) or lower (negative) what an issued invoice charges, with a description and a reason. Owner only: requires contextual invoice.correct and the current version. The adjusted total may not be negative or below what is allocated to the invoice."
    )]
    public static async Task<IResult> AdjustInvoice(
        Guid propertyId,
        Guid invoiceId,
        [FromBody] AdjustInvoiceRequest request,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new AdjustInvoiceCommand(
                propertyId,
                invoiceId,
                request.Amount,
                request.Description,
                request.Reason,
                request.Version
            ),
            cancellationToken
        );
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Ok(mapper.Map<InvoiceChangedResponse>(result.Value));
    }

    [EndpointSummary("Cancel issued invoice")]
    [EndpointDescription(
        "Cancel an issued invoice with a reason; its sources become available to another invoice. Owner only: requires contextual invoice.correct and the current version. Refused while a payment is allocated to the invoice or it has adjustments."
    )]
    public static async Task<IResult> CancelIssuedInvoice(
        Guid propertyId,
        Guid invoiceId,
        [FromBody] CancelIssuedInvoiceRequest request,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new CancelIssuedInvoiceCommand(propertyId, invoiceId, request.Reason, request.Version),
            cancellationToken
        );
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Ok(mapper.Map<InvoiceChangedResponse>(result.Value));
    }

    [EndpointSummary("Create settlement invoice")]
    [EndpointDescription(
        "Create the settlement invoice draft of an ended Contract: everything owed up to the end date that is not yet invoiced, including finalized arrears charges. Leftover drafts of the Contract are cancelled, and prepaid days after the end date are taken off the issued invoices by a system adjustment; allocations above an invoice's new total are reversed back to their payments. Requires contextual invoice.manage. The Idempotency-Key header is required. A Contract has at most one settlement invoice that is not cancelled."
    )]
    public static async Task<IResult> CreateSettlementInvoice(
        Guid propertyId,
        [FromBody] CreateSettlementInvoiceRequest request,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new CreateSettlementInvoiceCommand(propertyId, request.ContractId),
            cancellationToken
        );
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Ok(mapper.Map<InvoiceSettlementResponse>(result.Value));
    }
}
