using AutoMapper;
using BHMS_Backend.Application.Billing.Charges.Queries.ListFinalizedCharges;
using BHMS_Backend.Web.Contracts;
using Microsoft.AspNetCore.Mvc;

namespace BHMS_Backend.Web.Endpoints;

public sealed class FinalizedCharges : IEndpointGroup
{
    public static string? RoutePrefix => "/api/v1/properties/{propertyId:guid}/finalized-charges";

    public static void Map(RouteGroupBuilder groupBuilder)
    {
        groupBuilder
            .MapGet(ListFinalizedCharges)
            .Produces<IReadOnlyList<FinalizedChargeResponse>>(StatusCodes.Status200OK);
    }

    [EndpointSummary("List finalized charges")]
    [EndpointDescription(
        "Return the finalized arrears charges of a Contract or a period of the selected Property, oldest month first, each with the breakdown it was finalized with. Requires contextual billing.read and contractId, billingPeriodId or both. These charges never change; invoicing reads them."
    )]
    public static async Task<IResult> ListFinalizedCharges(
        Guid propertyId,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken,
        [FromQuery] Guid? contractId = null,
        [FromQuery] Guid? billingPeriodId = null
    )
    {
        var result = await sender.Send(
            new ListFinalizedChargesQuery(propertyId, contractId, billingPeriodId),
            cancellationToken
        );
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Ok(mapper.Map<List<FinalizedChargeResponse>>(result.Value));
    }
}
