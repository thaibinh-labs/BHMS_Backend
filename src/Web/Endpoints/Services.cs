using AutoMapper;
using BHMS_Backend.Application.Billing.Services;
using BHMS_Backend.Application.Billing.Services.Commands.CancelPolicyVersion;
using BHMS_Backend.Application.Billing.Services.Commands.CreatePolicySeries;
using BHMS_Backend.Application.Billing.Services.Commands.CreatePolicyVersion;
using BHMS_Backend.Application.Billing.Services.Commands.CreateService;
using BHMS_Backend.Application.Billing.Services.Commands.PublishPolicyVersion;
using BHMS_Backend.Application.Billing.Services.Commands.SetDefaultPolicySeries;
using BHMS_Backend.Application.Billing.Services.Commands.UpdatePolicySeries;
using BHMS_Backend.Application.Billing.Services.Commands.UpdatePolicyVersion;
using BHMS_Backend.Application.Billing.Services.Commands.UpdateService;
using BHMS_Backend.Application.Billing.Services.Queries.ListServices;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Web.Contracts;
using Microsoft.AspNetCore.Mvc;

namespace BHMS_Backend.Web.Endpoints;

public sealed class Services : IEndpointGroup
{
    public static string? RoutePrefix => "/api/v1/properties/{propertyId:guid}/services";

    public static void Map(RouteGroupBuilder groupBuilder)
    {
        groupBuilder
            .MapPost(CreateService)
            .Produces<ServiceChangedResponse>(StatusCodes.Status201Created)
            .WithIdempotency(Capabilities.BillingManage, propertyScoped: true, required: true);
        groupBuilder
            .MapGet(ListServices)
            .Produces<IReadOnlyList<ServiceResponse>>(StatusCodes.Status200OK);
        groupBuilder
            .MapPut(UpdateService, "/{serviceId:guid}")
            .Produces<ServiceChangedResponse>(StatusCodes.Status200OK);
        groupBuilder
            .MapPost(CreatePolicySeries, "/{serviceId:guid}/series")
            .Produces<ServiceChangedResponse>(StatusCodes.Status201Created);
        groupBuilder
            .MapPut(UpdatePolicySeries, "/{serviceId:guid}/series/{seriesId:guid}")
            .Produces<ServiceChangedResponse>(StatusCodes.Status200OK);
        groupBuilder
            .MapPost(SetDefaultPolicySeries, "/{serviceId:guid}/series/{seriesId:guid}/default")
            .Produces<ServiceChangedResponse>(StatusCodes.Status200OK);
        groupBuilder
            .MapPost(CreatePolicyVersion, "/{serviceId:guid}/series/{seriesId:guid}/versions")
            .Produces<ServiceChangedResponse>(StatusCodes.Status201Created);
        groupBuilder
            .MapPut(UpdatePolicyVersion, "/{serviceId:guid}/versions/{versionId:guid}")
            .Produces<ServiceChangedResponse>(StatusCodes.Status200OK);
        groupBuilder
            .MapPost(PublishPolicyVersion, "/{serviceId:guid}/versions/{versionId:guid}/publish")
            .Produces<ServiceChangedResponse>(StatusCodes.Status200OK);
        groupBuilder
            .MapPost(CancelPolicyVersion, "/{serviceId:guid}/versions/{versionId:guid}/cancel")
            .Produces<ServiceChangedResponse>(StatusCodes.Status200OK);
    }

    [EndpointSummary("Create service")]
    [EndpointDescription(
        "Create a service of the selected Property with its default price series. Requires contextual billing.manage. The Idempotency-Key header is required. category is electricity, water or other; a Property has at most one electricity and one water service (409 duplicate_resource). timing is prepaid or arrears and never changes. The code is unique in the Property. initialPrice (optional) adds the first price of the default series, already applying: startMonth, method, and unitPrice or fixedAmount as the method needs; not_applicable or a method that does not fit the service or timing is 400 on Method."
    )]
    public static async Task<IResult> CreateService(
        Guid propertyId,
        [FromBody] CreateServiceRequest request,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new CreateServiceCommand(
                propertyId,
                request.Code,
                request.Name,
                request.Category,
                request.SeriesName,
                request.Timing,
                request.InitialPrice is { } price
                    ? new InitialPrice(
                        price.StartMonth,
                        price.Method,
                        price.UnitPrice,
                        price.FixedAmount
                    )
                    : null
            ),
            cancellationToken
        );
        return Created(propertyId, result, mapper);
    }

    [EndpointSummary("List services")]
    [EndpointDescription(
        "Return every service of the selected Property by code, each with its price series (default first) and their versions (latest start month first, cancelled ones included). Requires contextual billing.read."
    )]
    public static async Task<IResult> ListServices(
        Guid propertyId,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(new ListServicesQuery(propertyId), cancellationToken);
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Ok(mapper.Map<List<ServiceResponse>>(result.Value));
    }

    [EndpointSummary("Rename service")]
    [EndpointDescription(
        "Change the name of a service. Requires contextual billing.manage and the current version. Code and category never change; a service is stopped with a not_applicable version, never deleted."
    )]
    public static async Task<IResult> UpdateService(
        Guid propertyId,
        Guid serviceId,
        [FromBody] UpdateServiceRequest request,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    ) =>
        Ok(
            await sender.Send(
                new UpdateServiceCommand(propertyId, serviceId, request.Name, request.Version),
                cancellationToken
            ),
            mapper
        );

    [EndpointSummary("Create price series")]
    [EndpointDescription(
        "Add a price series to a service, for example a lower price some Contracts are assigned. Requires contextual billing.manage. timing is prepaid or arrears and never changes."
    )]
    public static async Task<IResult> CreatePolicySeries(
        Guid propertyId,
        Guid serviceId,
        [FromBody] CreatePolicySeriesRequest request,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    ) =>
        Created(
            propertyId,
            await sender.Send(
                new CreatePolicySeriesCommand(propertyId, serviceId, request.Name, request.Timing),
                cancellationToken
            ),
            mapper
        );

    [EndpointSummary("Rename price series")]
    [EndpointDescription(
        "Change the name of a price series. Requires contextual billing.manage and the series version."
    )]
    public static async Task<IResult> UpdatePolicySeries(
        Guid propertyId,
        Guid serviceId,
        Guid seriesId,
        [FromBody] UpdatePolicySeriesRequest request,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    ) =>
        Ok(
            await sender.Send(
                new UpdatePolicySeriesCommand(
                    propertyId,
                    serviceId,
                    seriesId,
                    request.Name,
                    request.Version
                ),
                cancellationToken
            ),
            mapper
        );

    [EndpointSummary("Set default price series")]
    [EndpointDescription(
        "Make a series the default of its service; the previous default stops being it. Contracts without their own assignment use the default. Requires contextual billing.manage and the series version."
    )]
    public static async Task<IResult> SetDefaultPolicySeries(
        Guid propertyId,
        Guid serviceId,
        Guid seriesId,
        [FromBody] ContractVersionRequest request,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    ) =>
        Ok(
            await sender.Send(
                new SetDefaultPolicySeriesCommand(propertyId, serviceId, seriesId, request.Version),
                cancellationToken
            ),
            mapper
        );

    [EndpointSummary("Create price version")]
    [EndpointDescription(
        "Add a draft price version to a series from startMonth (YYYY-MM). Requires contextual billing.manage. method is metered_room (unit price per kWh or m3, electricity and water only), fixed_per_room or fixed_per_person (fixedAmount per month), quantity (unit price, other services only), included or not_applicable (no price). A prepaid series takes only fixed, included or not_applicable versions. Publish it to apply."
    )]
    public static async Task<IResult> CreatePolicyVersion(
        Guid propertyId,
        Guid serviceId,
        Guid seriesId,
        [FromBody] PolicyVersionRequest request,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    ) =>
        Created(
            propertyId,
            await sender.Send(
                new CreatePolicyVersionCommand(
                    propertyId,
                    serviceId,
                    seriesId,
                    request.StartMonth,
                    request.Method,
                    request.UnitPrice,
                    request.FixedAmount,
                    request.Note
                ),
                cancellationToken
            ),
            mapper
        );

    [EndpointSummary("Update price version")]
    [EndpointDescription(
        "Change a draft or active price version with the same rules as create. Requires contextual billing.manage and the version's current version. Changing an active version needs a reason, and its start month must stay free among the active versions of the series. A cancelled version returns 409 lifecycle_conflict."
    )]
    public static async Task<IResult> UpdatePolicyVersion(
        Guid propertyId,
        Guid serviceId,
        Guid versionId,
        [FromBody] UpdatePolicyVersionRequest request,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    ) =>
        Ok(
            await sender.Send(
                new UpdatePolicyVersionCommand(
                    propertyId,
                    serviceId,
                    versionId,
                    request.StartMonth,
                    request.Method,
                    request.UnitPrice,
                    request.FixedAmount,
                    request.Note,
                    request.Version,
                    request.Reason
                ),
                cancellationToken
            ),
            mapper
        );

    [EndpointSummary("Publish price version")]
    [EndpointDescription(
        "Make a draft version apply from its start month: a period uses the active version with the latest start not after it. Requires contextual billing.manage and the current version. Another active version of the series starting in the same month returns 409 lifecycle_conflict."
    )]
    public static async Task<IResult> PublishPolicyVersion(
        Guid propertyId,
        Guid serviceId,
        Guid versionId,
        [FromBody] ContractVersionRequest request,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    ) =>
        Ok(
            await sender.Send(
                new PublishPolicyVersionCommand(propertyId, serviceId, versionId, request.Version),
                cancellationToken
            ),
            mapper
        );

    [EndpointSummary("Cancel price version")]
    [EndpointDescription(
        "Cancel an active version nothing has used yet, with a reason. Periods then use the version before it. Requires contextual billing.manage and the current version. A draft or cancelled version returns 409 lifecycle_conflict."
    )]
    public static async Task<IResult> CancelPolicyVersion(
        Guid propertyId,
        Guid serviceId,
        Guid versionId,
        [FromBody] CancelPolicyVersionRequest request,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    ) =>
        Ok(
            await sender.Send(
                new CancelPolicyVersionCommand(
                    propertyId,
                    serviceId,
                    versionId,
                    request.Reason,
                    request.Version
                ),
                cancellationToken
            ),
            mapper
        );

    private static IResult Ok(Result<ServiceChangedDto> result, IMapper mapper) =>
        result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Ok(mapper.Map<ServiceChangedResponse>(result.Value));

    private static IResult Created(
        Guid propertyId,
        Result<ServiceChangedDto> result,
        IMapper mapper
    ) =>
        result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Created(
                $"/api/v1/properties/{propertyId:D}/services",
                mapper.Map<ServiceChangedResponse>(result.Value)
            );
}
