using AutoMapper;
using BHMS_Backend.Application.Payments.Queries.GetDebtTotals;
using BHMS_Backend.Application.Payments.Queries.SearchDebt;
using BHMS_Backend.Web.Contracts;
using Microsoft.AspNetCore.Mvc;

namespace BHMS_Backend.Web.Endpoints;

public sealed class Debt : IEndpointGroup
{
    public static string? RoutePrefix => "/api/v1/properties/{propertyId:guid}/debt";

    public static void Map(RouteGroupBuilder groupBuilder)
    {
        groupBuilder
            .MapPost(SearchDebt, "/search")
            .Produces<PageResponse<DebtRowResponse>>(StatusCodes.Status200OK);
        groupBuilder
            .MapPost(GetDebtTotals, "/totals")
            .Produces<DebtTotalsResponse>(StatusCodes.Status200OK);
    }

    [EndpointSummary("Search debt")]
    [EndpointDescription(
        "Issued invoices that still owe money, oldest due date first, with paid, outstanding, settlement status and overdue. Debt is derived from invoices and allocations, never stored. Requires contextual invoice.read."
    )]
    public static async Task<IResult> SearchDebt(
        Guid propertyId,
        [FromBody] SearchDebtRequest request,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new SearchDebtQuery(
                propertyId,
                request.ContractId,
                request.RoomCode,
                request.OverdueOnly,
                request.Recipient,
                request.DueFrom,
                request.DueTo,
                request.MinOutstanding,
                request.MaxOutstanding
            )
            {
                Page = request.Page,
                PageSize = request.PageSize,
            },
            cancellationToken
        );
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Ok(mapper.Map<PageResponse<DebtRowResponse>>(result.Value));
    }

    [EndpointSummary("Get debt totals")]
    [EndpointDescription(
        "Count, outstanding and overdue amount of the debt the given filters match. Requires contextual invoice.read."
    )]
    public static async Task<IResult> GetDebtTotals(
        Guid propertyId,
        [FromBody] DebtTotalsRequest request,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new GetDebtTotalsQuery(
                propertyId,
                request.ContractId,
                request.RoomCode,
                request.OverdueOnly,
                request.Recipient,
                request.DueFrom,
                request.DueTo,
                request.MinOutstanding,
                request.MaxOutstanding
            ),
            cancellationToken
        );
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Ok(mapper.Map<DebtTotalsResponse>(result.Value));
    }
}
