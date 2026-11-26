namespace BHMS_Backend.Application.Common.Auditing;

public interface IAuditedRequest
{
    AuditOperationDefinition AuditOperation { get; }

    string AuditAction => AuditOperation.Action;

    string AuditResourceType => AuditOperation.ResourceType;

    Guid? AuditResourceId { get; }

    /// <summary>True when the resource is the signed-in user's own account, named by the actor id.</summary>
    bool AuditResourceIsActor => false;

    Guid? AuditPropertyId { get; }

    string? AuditWorkflowReference { get; }
}
