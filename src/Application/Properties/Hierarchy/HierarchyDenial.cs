using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;

namespace BHMS_Backend.Application.Properties.Hierarchy;

internal static class HierarchyDenial
{
    public static Task<Result<T>> RejectAsync<T>(
        IApplicationDbContext context,
        IApplicationTransaction transaction,
        IAuditService auditService,
        AuditActorSnapshot actor,
        IAuditedRequest request,
        ApplicationError error,
        CancellationToken cancellationToken
    )
    {
        var denial = error.DenialReasonCode is null
            ? null
            : AuditEventFactory.Denied(
                request.AuditOperation,
                actor,
                request.AuditResourceId,
                request.AuditPropertyId,
                error.DenialReasonCode,
                request.AuditWorkflowReference
            );
        return PropertyMutationRejection.RejectAsync<T>(
            context,
            transaction,
            auditService,
            error,
            cancellationToken,
            denial
        );
    }
}
