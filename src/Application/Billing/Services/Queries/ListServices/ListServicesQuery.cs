using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Billing.Services.Queries.ListServices;

/// <summary>Every service of the route Property with its series and versions, newest first.</summary>
[Authorize(Capabilities.BillingRead, AuthorizationScope.Property)]
public sealed record ListServicesQuery(Guid PropertyId)
    : IRequest<Result<IReadOnlyList<ServiceDto>>>,
        IPropertyRequest;
