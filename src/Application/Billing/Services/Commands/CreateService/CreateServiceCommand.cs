using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Billing.Services.Commands.CreateService;

/// <summary>Creates a service with its default price series (DEC-091). Electricity and water exist at most once per Property.</summary>
[Audited(AuditAction.CreateService)]
[Authorize(Capabilities.BillingManage, AuthorizationScope.Property)]
public sealed record CreateServiceCommand(
    Guid PropertyId,
    string Code,
    string Name,
    string Category,
    string SeriesName,
    string Timing
) : IRequest<Result<ServiceChangedDto>>, IPropertyRequest, ITransactionalRequest
{
    public IReadOnlyDictionary<string, Func<ApplicationError>> UniqueConstraints =>
        ServiceConstraintNames.Errors;
}
