using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Properties.Hierarchy;

internal static class HierarchyDenial
{
    public static async Task WriteAsync(
        IApplicationTransaction transaction,
        IAuditService auditService,
        AuditActorSnapshot actor,
        IAuditedRequest request,
        string reasonCode,
        CancellationToken cancellationToken)
    {
        await transaction.RollbackAsync(cancellationToken);
        await auditService.WriteDeniedAsync(
            AuditEventFactory.Denied(
                request.AuditOperation,
                actor,
                request.AuditResourceId,
                request.AuditPropertyId,
                reasonCode,
                request.AuditWorkflowReference),
            cancellationToken);
    }
}
