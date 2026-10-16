namespace BHMS_Backend.Application.Common.Auditing;

public interface IAuditedRequest
{
    AuditOperationDefinition AuditOperation { get; }

    string AuditAction => AuditOperation.Action;

    string AuditResourceType => AuditOperation.ResourceType;

    Guid? AuditResourceId { get; }

    Guid? AuditPropertyId { get; }

    string? AuditWorkflowReference { get; }
}
