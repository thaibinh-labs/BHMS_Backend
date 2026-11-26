using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Properties.Hierarchy.Buildings.Auditing;

namespace BHMS_Backend.Application.Properties.Hierarchy.Buildings.Commands.SetBuildingStatus;

[Authorize(Capabilities.PropertyManage, AuthorizationScope.Property)]
public sealed record SetBuildingStatusCommand(
    Guid PropertyId,
    Guid BuildingId,
    bool Reactivate,
    string Reason,
    uint Version
) : IRequest<Result<BuildingDto>>, IPropertyRequest, IAuditedRequest, ITransactionalRequest
{
    public string AuditAction => AuditOperation.Action;

    AuditOperationDefinition IAuditedRequest.AuditOperation => AuditOperation;

    internal AuditOperationDefinition AuditOperation =>
        BuildingAuditDefinitions.For(
            Reactivate
                ? Common.Auditing.AuditAction.ReactivateBuilding
                : Common.Auditing.AuditAction.DeactivateBuilding
        );

    public string AuditResourceType => AuditOperation.ResourceType;

    public Guid? AuditResourceId => BuildingId;

    public Guid? AuditPropertyId => PropertyId;

    public string? AuditWorkflowReference => null;
}
