using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Billing.Services.Commands.CreateService;

/// <summary>
/// Creates a service with its default price series (DEC-091), and with its first price already
/// applying when one is given. Electricity and water exist at most once per Property.
/// </summary>
[Audited(AuditAction.CreateService)]
[Authorize(Capabilities.BillingManage, AuthorizationScope.Property)]
public sealed record CreateServiceCommand(
    Guid PropertyId,
    string Code,
    string Name,
    string Category,
    string SeriesName,
    string Timing,
    InitialPrice? InitialPrice = null
) : IRequest<Result<ServiceChangedDto>>, IPropertyRequest, ITransactionalRequest
{
    public IReadOnlyDictionary<string, Func<ApplicationError>> UniqueConstraints =>
        ServiceConstraintNames.Errors;
}

/// <summary>The price the default series applies from a month on, published with the service.</summary>
public sealed record InitialPrice(
    string StartMonth,
    string Method,
    long? UnitPrice,
    long? FixedAmount
);
