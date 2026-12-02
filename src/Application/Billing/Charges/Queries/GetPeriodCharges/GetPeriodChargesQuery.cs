using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Billing.Charges.Queries.GetPeriodCharges;

/// <summary>
/// The arrears charges of every Contract of a period, computed now with the same calculator
/// finalization uses, and what still blocks each one. Finalized Contracts show their stored
/// charges.
/// </summary>
[Authorize(Capabilities.BillingRead, AuthorizationScope.Property)]
public sealed record GetPeriodChargesQuery(Guid PropertyId, Guid BillingPeriodId)
    : IRequest<Result<PeriodChargesDto>>,
        IPropertyRequest;
