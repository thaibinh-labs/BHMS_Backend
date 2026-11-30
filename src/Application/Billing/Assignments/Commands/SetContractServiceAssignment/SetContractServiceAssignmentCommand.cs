using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Billing.Assignments.Commands.SetContractServiceAssignment;

/// <summary>
/// Changes what a Contract uses for a service from a month on: another series of the service,
/// <c>not_applicable</c>, or <c>default</c>. Every change is a new record with its reason; the
/// earlier ones stay as history (DEC-091).
/// </summary>
[Audited(AuditAction.AssignContractService)]
[Authorize(Capabilities.BillingManage, AuthorizationScope.Property)]
public sealed record SetContractServiceAssignmentCommand(
    Guid PropertyId,
    Guid ContractId,
    Guid ServiceId,
    string StartMonth,
    string Choice,
    string Reason,
    Guid? SeriesId = null
) : IRequest<Result<ServiceAssignmentDto>>, IPropertyRequest, ITransactionalRequest;
