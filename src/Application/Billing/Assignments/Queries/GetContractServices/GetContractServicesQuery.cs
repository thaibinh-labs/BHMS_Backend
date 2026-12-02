using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Billing.Assignments.Queries.GetContractServices;

/// <summary>
/// What a Contract uses for every service of its Property in a month (the current month when
/// none is given), with the full history of its assignments.
/// </summary>
[Authorize(Capabilities.BillingRead, AuthorizationScope.Property)]
public sealed record GetContractServicesQuery(Guid PropertyId, Guid ContractId, string? Month)
    : IRequest<Result<ContractServicesDto>>,
        IPropertyRequest;
