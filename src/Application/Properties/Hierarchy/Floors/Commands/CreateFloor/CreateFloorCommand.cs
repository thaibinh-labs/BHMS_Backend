using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Properties.Hierarchy.Floors.Auditing;

namespace BHMS_Backend.Application.Properties.Hierarchy.Floors.Commands.CreateFloor;

[Authorize(Capabilities.PropertyManage, AuthorizationScope.Property)]
public sealed record CreateFloorCommand(
    Guid PropertyId,
    Guid BuildingId,
    string Code,
    string Name,
    int? DisplayOrder
) : IRequest<Result<FloorDto>>, IPropertyRequest, IAuditedRequest, ITransactionalRequest
{
    public string AuditAction => AuditOperation.Action;

    AuditOperationDefinition IAuditedRequest.AuditOperation => AuditOperation;

    internal AuditOperationDefinition AuditOperation =>
        FloorAuditDefinitions.For(Common.Auditing.AuditAction.CreateFloor);

    public string AuditResourceType => AuditOperation.ResourceType;

    public Guid? AuditResourceId => null;

    public Guid? AuditPropertyId => PropertyId;

    public string? AuditWorkflowReference => null;

    public IReadOnlyDictionary<string, Func<ApplicationError>> UniqueConstraints =>
        new Dictionary<string, Func<ApplicationError>>
        {
            [PropertyConstraintNames.FloorNormalizedCodeUnique] = FloorErrors.DuplicateCode,
        };
}
