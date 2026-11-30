using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Billing.Charges.Queries.ListFinalizedCharges;

public sealed record FinalizedChargeDto(
    Guid Id,
    Guid BillingPeriodId,
    string Month,
    Guid ContractId,
    ChargeLineDto Charge,
    DateTimeOffset FinalizedAt
);

/// <summary>
/// The finalized arrears charges of a Contract or a period, the source invoicing reads
/// (REQ-CHARGE-006). At least one of the two filters is given.
/// </summary>
[Authorize(Capabilities.BillingRead, AuthorizationScope.Property)]
public sealed record ListFinalizedChargesQuery(
    Guid PropertyId,
    Guid? ContractId,
    Guid? BillingPeriodId
) : IRequest<Result<IReadOnlyList<FinalizedChargeDto>>>, IPropertyRequest;
