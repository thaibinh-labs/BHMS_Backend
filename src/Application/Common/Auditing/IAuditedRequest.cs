namespace BHMS_Backend.Application.Common.Auditing;

public interface IAuditedRequest
{
    string AuditAction { get; }
    string AuditResourceType { get; }
    string? AuditResourceId { get; }
    string? AuditPropertyId { get; }
    string? AuditWorkflowReference { get; }
}
