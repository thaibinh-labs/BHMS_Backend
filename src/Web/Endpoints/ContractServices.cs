using AutoMapper;
using BHMS_Backend.Application.Billing.Assignments.Commands.SetContractServiceAssignment;
using BHMS_Backend.Application.Billing.Assignments.Queries.GetContractServices;
using BHMS_Backend.Web.Contracts;
using Microsoft.AspNetCore.Mvc;

namespace BHMS_Backend.Web.Endpoints;

public sealed class ContractServices : IEndpointGroup
{
    public static string? RoutePrefix =>
        "/api/v1/properties/{propertyId:guid}/contracts/{contractId:guid}/services";

    public static void Map(RouteGroupBuilder groupBuilder)
    {
        groupBuilder
            .MapGet(GetContractServices)
            .Produces<ContractServicesResponse>(StatusCodes.Status200OK);
        groupBuilder
            .MapPost(SetContractService)
            .Produces<ServiceAssignmentResponse>(StatusCodes.Status201Created);
    }

    [EndpointSummary("Get Contract services")]
    [EndpointDescription(
        "Return what a Contract uses for every service of its Property in a month (month as YYYY-MM, the current month when absent), and every assignment it ever had. Requires contextual billing.read. source is default (the service's default series) or assignment; applies is false for not_applicable. version is the active version with the latest start month not after the month, or null when the series has none yet."
    )]
    public static async Task<IResult> GetContractServices(
        Guid propertyId,
        Guid contractId,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken,
        [FromQuery] string? month = null
    )
    {
        var result = await sender.Send(
            new GetContractServicesQuery(propertyId, contractId, month),
            cancellationToken
        );
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Ok(mapper.Map<ContractServicesResponse>(result.Value));
    }

    [EndpointSummary("Set Contract service")]
    [EndpointDescription(
        "Change what a Contract uses for a service from startMonth (YYYY-MM) on, with a reason. Requires contextual billing.manage. choice is series (seriesId of another series of the same service), not_applicable, or default (back to the default series). The Contract is draft, pending_signature or active; otherwise 409 lifecycle_conflict. Every change is a new record; the earlier ones stay as history."
    )]
    public static async Task<IResult> SetContractService(
        Guid propertyId,
        Guid contractId,
        [FromBody] SetContractServiceRequest request,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new SetContractServiceAssignmentCommand(
                propertyId,
                contractId,
                request.ServiceId,
                request.StartMonth,
                request.Choice,
                request.Reason,
                request.SeriesId
            ),
            cancellationToken
        );
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Created(
                $"/api/v1/properties/{propertyId:D}/contracts/{contractId:D}/services",
                mapper.Map<ServiceAssignmentResponse>(result.Value)
            );
    }
}
