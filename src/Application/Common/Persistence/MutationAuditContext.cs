using BHMS_Backend.Application.Common.Auditing;

namespace BHMS_Backend.Application.Common.Persistence;

public sealed record MutationAuditContext(
    AuditOperationDefinition Operation,
    AuditActorSnapshot Actor,
    Guid? ResourceId,
    Guid? PropertyId,
    string? WorkflowReference = null
);
