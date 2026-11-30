using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Billing.Periods.Commands.OpenBillingPeriod;

/// <summary>
/// Opens the first period of a Property from <see cref="StartDate"/>, or the next month once its
/// first day has arrived. Periods never overlap and never leave a gap.
/// </summary>
[Audited(AuditAction.OpenBillingPeriod)]
[Authorize(Capabilities.BillingManage, AuthorizationScope.Property)]
public sealed record OpenBillingPeriodCommand(Guid PropertyId, DateOnly? StartDate = null)
    : IRequest<Result<BillingPeriodDto>>,
        IPropertyRequest,
        ITransactionalRequest
{
    public IReadOnlyDictionary<string, Func<ApplicationError>> UniqueConstraints =>
        new Dictionary<string, Func<ApplicationError>>
        {
            [BillingPeriodConstraintNames.CodeUnique] = BillingPeriodErrors.Duplicate,
        };
}
