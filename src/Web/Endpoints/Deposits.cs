using AutoMapper;
using BHMS_Backend.Application.Contracts.Queries.ListDeposits;
using BHMS_Backend.Web.Contracts;
using Microsoft.AspNetCore.Mvc;

namespace BHMS_Backend.Web.Endpoints;

public sealed class Deposits : IEndpointGroup
{
    public static string? RoutePrefix => "/api/v1/properties/{propertyId:guid}/deposits";

    public static void Map(RouteGroupBuilder groupBuilder)
    {
        groupBuilder.AddEndpointFilter<NoStoreFilter>();
        groupBuilder
            .MapPost(SearchDeposits, "/search")
            .Produces<PageResponse<DepositSummaryResponse>>(StatusCodes.Status200OK);
    }

    [EndpointSummary("Search deposits")]
    [EndpointDescription(
        "List the Contract deposits of the selected Property for reconciliation. Requires contextual contract.read, which a Cashier has. Voided records are included and marked with status voided and their reason. Filter by contractId, roomId, status, method and a collectedFrom and collectedTo range. Criteria combine with AND. Scope applies before filters, totalCount and paging. Newest collection date first; page defaults to 1 and pageSize to 20, at most 100. A deposit is not a Payment and never reduces a Debt."
    )]
    public static async Task<IResult> SearchDeposits(
        Guid propertyId,
        [FromBody] SearchDepositsRequest request,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new ListDepositsQuery(
                propertyId,
                request.ContractId,
                request.RoomId,
                request.Status,
                request.Method,
                request.CollectedFrom,
                request.CollectedTo
            )
            {
                Page = request.Page,
                PageSize = request.PageSize,
            },
            cancellationToken
        );
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Ok(mapper.Map<PageResponse<DepositSummaryResponse>>(result.Value));
    }
}
