using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Properties.Hierarchy.Buildings.Commands.CreateBuilding;

[Audited(AuditAction.CreateBuilding)]
[Authorize(Capabilities.PropertyManage, AuthorizationScope.Property)]
public sealed record CreateBuildingCommand(Guid PropertyId, string Code, string Name)
    : IRequest<Result<BuildingDto>>,
        IPropertyRequest,
        ITransactionalRequest
{
    public IReadOnlyDictionary<string, Func<ApplicationError>> UniqueConstraints =>
        new Dictionary<string, Func<ApplicationError>>
        {
            [PropertyConstraintNames.BuildingNormalizedCodeUnique] = BuildingErrors.DuplicateCode,
        };
}
