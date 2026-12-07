using AutoMapper;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Payments;
using BHMS_Backend.Application.Payments.Commands.AllocatePayment;
using BHMS_Backend.Application.Payments.Commands.RecordPayment;
using BHMS_Backend.Application.Payments.Queries.GetPayment;
using BHMS_Backend.Application.Payments.Queries.GetPaymentTotals;
using BHMS_Backend.Application.Payments.Queries.SearchPayments;
using BHMS_Backend.Web.Contracts;
using Microsoft.AspNetCore.Mvc;

namespace BHMS_Backend.Web.Endpoints;

public sealed class Payments : IEndpointGroup
{
    public static string? RoutePrefix => "/api/v1/properties/{propertyId:guid}/payments";

    public static void Map(RouteGroupBuilder groupBuilder)
    {
        groupBuilder
            .MapPost(RecordPayment, "/")
            .Produces<PaymentChangedResponse>(StatusCodes.Status201Created)
            .WithIdempotency(Capabilities.PaymentRecord, propertyScoped: true, required: true);
        groupBuilder
            .MapPost(SearchPayments, "/search")
            .Produces<PageResponse<PaymentSummaryResponse>>(StatusCodes.Status200OK);
        groupBuilder
            .MapPost(GetPaymentTotals, "/totals")
            .Produces<PaymentTotalsResponse>(StatusCodes.Status200OK);
        groupBuilder
            .MapGet(GetPayment, "/{paymentId:guid}")
            .Produces<PaymentResponse>(StatusCodes.Status200OK);
        groupBuilder
            .MapPost(AllocatePayment, "/{paymentId:guid}/allocations")
            .Produces<PaymentChangedResponse>(StatusCodes.Status200OK);
    }

    [EndpointSummary("Record payment")]
    [EndpointDescription(
        "Record money received, optionally allocating parts of it to issued invoices of the Property. Requires contextual payment.record. The Idempotency-Key header is required. The amount is above zero, the date is not in the future, and a bank transfer needs a reference. An allocation may not exceed the payment or what its invoice still owes."
    )]
    public static async Task<IResult> RecordPayment(
        Guid propertyId,
        [FromBody] RecordPaymentRequest request,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new RecordPaymentCommand(
                propertyId,
                request.ContractId,
                request.Amount,
                request.PaymentDate,
                request.Method,
                request.Reference,
                request.Note,
                [
                    .. request.Allocations.Select(allocation => new AllocationInput(
                        allocation.InvoiceId,
                        allocation.Amount
                    )),
                ]
            ),
            cancellationToken
        );
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Created(
                $"/api/v1/properties/{propertyId:D}/payments/{result.Value.Id:D}",
                mapper.Map<PaymentChangedResponse>(result.Value)
            );
    }

    [EndpointSummary("Search payments")]
    [EndpointDescription(
        "Search payments of the selected Property by code, Contract, date range, method and whether money is still unallocated. Requires contextual payment.record."
    )]
    public static async Task<IResult> SearchPayments(
        Guid propertyId,
        [FromBody] SearchPaymentsRequest request,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new SearchPaymentsQuery(
                propertyId,
                request.ContractId,
                request.Code,
                request.From,
                request.To,
                request.Method,
                request.UnallocatedOnly
            )
            {
                Page = request.Page,
                PageSize = request.PageSize,
            },
            cancellationToken
        );
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Ok(mapper.Map<PageResponse<PaymentSummaryResponse>>(result.Value));
    }

    [EndpointSummary("Get payment totals")]
    [EndpointDescription(
        "Count and totals, in all and by method, of the payments the given filters match; the cashier's end-of-day check. Requires contextual payment.record."
    )]
    public static async Task<IResult> GetPaymentTotals(
        Guid propertyId,
        [FromBody] PaymentTotalsRequest request,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new GetPaymentTotalsQuery(
                propertyId,
                request.ContractId,
                request.Code,
                request.From,
                request.To,
                request.Method,
                request.UnallocatedOnly
            ),
            cancellationToken
        );
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Ok(mapper.Map<PaymentTotalsResponse>(result.Value));
    }

    [EndpointSummary("Get payment")]
    [EndpointDescription(
        "Get a payment with its allocations and what is still unallocated. Requires contextual payment.record."
    )]
    public static async Task<IResult> GetPayment(
        Guid propertyId,
        Guid paymentId,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new GetPaymentQuery(propertyId, paymentId),
            cancellationToken
        );
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Ok(mapper.Map<PaymentResponse>(result.Value));
    }

    [EndpointSummary("Allocate payment")]
    [EndpointDescription(
        "Allocate more of a payment's unallocated money to issued invoices. Requires contextual payment.record and the current version. An allocation may not exceed what is left of the payment or what its invoice still owes."
    )]
    public static async Task<IResult> AllocatePayment(
        Guid propertyId,
        Guid paymentId,
        [FromBody] AllocatePaymentRequest request,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new AllocatePaymentCommand(
                propertyId,
                paymentId,
                [
                    .. request.Allocations.Select(allocation => new AllocationInput(
                        allocation.InvoiceId,
                        allocation.Amount
                    )),
                ],
                request.Version
            ),
            cancellationToken
        );
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Ok(mapper.Map<PaymentChangedResponse>(result.Value));
    }
}
