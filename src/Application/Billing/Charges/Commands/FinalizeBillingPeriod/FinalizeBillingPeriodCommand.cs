using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Billing.Charges.Commands.FinalizeBillingPeriod;

/// <summary>
/// Finalizes a period after its last day, once the period before it is final and nothing is
/// missing: every remaining charge is stored with its breakdown and the period is locked, in
/// one transaction. Any failure leaves the period open.
/// </summary>
[Audited(AuditAction.FinalizeBillingPeriod)]
[Authorize(Capabilities.BillingManage, AuthorizationScope.Property)]
public sealed record FinalizeBillingPeriodCommand(
    Guid PropertyId,
    Guid BillingPeriodId,
    uint Version
) : IRequest<Result<PeriodChargesDto>>, IPropertyRequest, ITransactionalRequest;
