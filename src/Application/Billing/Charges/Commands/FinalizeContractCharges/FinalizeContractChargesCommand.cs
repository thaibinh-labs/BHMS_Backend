using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Billing.Charges.Commands.FinalizeContractCharges;

/// <summary>
/// Finalizes the charges of a Contract that ended in or before the period, before the whole
/// period is finalized, so its settlement can be invoiced at once (DEC-088). The period
/// finalization then skips it.
/// </summary>
[Audited(AuditAction.FinalizeContractCharges)]
[Authorize(Capabilities.BillingManage, AuthorizationScope.Property)]
public sealed record FinalizeContractChargesCommand(
    Guid PropertyId,
    Guid BillingPeriodId,
    Guid ContractId
) : IRequest<Result<PeriodChargesDto>>, IPropertyRequest, ITransactionalRequest;
