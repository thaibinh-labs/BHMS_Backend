namespace BHMS_Backend.Application.Common.Auditing;

public interface IAuditedRequest
{
    string AuditAction { get; }
    string AuditResourceType { get; }
    Guid? AuditResourceId { get; }
    Guid? AuditPropertyId { get; }
    string? AuditWorkflowReference { get; }
}
