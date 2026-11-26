using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Properties.Auditing;

namespace BHMS_Backend.Application.Properties.Commands.UpdateProperty;

[Authorize(Capabilities.PropertyManage, AuthorizationScope.Property)]
public sealed record UpdatePropertyCommand(
    Guid PropertyId,
    string Name,
    string? Address,
    string? Description,
    uint Version
) : IRequest<Result<PropertyDto>>, IAuditedRequest, IPropertyRequest, ITransactionalRequest
{
    public string AuditAction => AuditOperation.Action;

    AuditOperationDefinition IAuditedRequest.AuditOperation => AuditOperation;

    internal AuditOperationDefinition AuditOperation =>
        PropertyAuditDefinitions.For(Common.Auditing.AuditAction.UpdateProperty);

    public string AuditResourceType => AuditOperation.ResourceType;

    public Guid? AuditResourceId => PropertyId;

    public Guid? AuditPropertyId => PropertyId;

    public string? AuditWorkflowReference => null;
}
