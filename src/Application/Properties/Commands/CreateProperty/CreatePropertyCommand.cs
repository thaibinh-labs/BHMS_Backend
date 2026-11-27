using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Properties.Commands.CreateProperty;

[Audited(AuditAction.CreateProperty)]
[Authorize(Capabilities.PropertyCreate)]
public sealed record CreatePropertyCommand(
    string Code,
    string Name,
    string? Address,
    string? Description
) : IRequest<Result<PropertyDto>>, ITransactionalRequest
{
    public IReadOnlyDictionary<string, Func<ApplicationError>> UniqueConstraints =>
        new Dictionary<string, Func<ApplicationError>>
        {
            [PropertyConstraintNames.PropertyNormalizedCodeUnique] = PropertyErrors.DuplicateCode,
        };
}
