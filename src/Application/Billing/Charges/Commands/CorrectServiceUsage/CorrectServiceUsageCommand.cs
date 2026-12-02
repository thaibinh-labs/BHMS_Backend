using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Billing.Charges.Commands.CorrectServiceUsage;

/// <summary>Replaces an official usage of an open period with a new quantity and a reason.</summary>
[Audited(AuditAction.CorrectServiceUsage)]
[Authorize(Capabilities.BillingManage, AuthorizationScope.Property)]
public sealed record CorrectServiceUsageCommand(
    Guid PropertyId,
    Guid BillingPeriodId,
    Guid ServiceUsageId,
    long Quantity,
    string Reason
) : IRequest<Result<ServiceUsageDto>>, IPropertyRequest, ITransactionalRequest
{
    public IReadOnlyDictionary<string, Func<ApplicationError>> UniqueConstraints =>
        new Dictionary<string, Func<ApplicationError>>
        {
            [ChargeConstraintNames.OneUsagePerService] = ChargeErrors.UsageExists,
        };
}
