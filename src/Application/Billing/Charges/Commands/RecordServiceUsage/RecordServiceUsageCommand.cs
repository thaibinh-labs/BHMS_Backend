using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Billing.Charges.Commands.RecordServiceUsage;

/// <summary>
/// Records how much of a quantity service a Contract used in an open period. One official
/// record per Contract, service and period; a wrong one is corrected.
/// </summary>
[Audited(AuditAction.RecordServiceUsage)]
[Authorize(Capabilities.BillingManage, AuthorizationScope.Property)]
public sealed record RecordServiceUsageCommand(
    Guid PropertyId,
    Guid BillingPeriodId,
    Guid ContractId,
    Guid ServiceId,
    long Quantity
) : IRequest<Result<ServiceUsageDto>>, IPropertyRequest, ITransactionalRequest
{
    public IReadOnlyDictionary<string, Func<ApplicationError>> UniqueConstraints =>
        new Dictionary<string, Func<ApplicationError>>
        {
            [ChargeConstraintNames.OneUsagePerService] = ChargeErrors.UsageExists,
        };
}
