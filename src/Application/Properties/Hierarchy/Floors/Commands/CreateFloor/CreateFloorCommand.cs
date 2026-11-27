using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Properties.Hierarchy.Floors.Commands.CreateFloor;

[Audited(AuditAction.CreateFloor)]
[Authorize(Capabilities.PropertyManage, AuthorizationScope.Property)]
public sealed record CreateFloorCommand(
    Guid PropertyId,
    Guid BuildingId,
    string Code,
    string Name,
    int? DisplayOrder
) : IRequest<Result<FloorDto>>, IPropertyRequest, ITransactionalRequest
{
    public IReadOnlyDictionary<string, Func<ApplicationError>> UniqueConstraints =>
        new Dictionary<string, Func<ApplicationError>>
        {
            [PropertyConstraintNames.FloorNormalizedCodeUnique] = FloorErrors.DuplicateCode,
        };
}
