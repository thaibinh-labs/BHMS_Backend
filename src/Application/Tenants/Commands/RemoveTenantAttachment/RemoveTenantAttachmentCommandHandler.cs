using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Tenants.Auditing;

namespace BHMS_Backend.Application.Tenants.Commands.RemoveTenantAttachment;

public sealed class RemoveTenantAttachmentCommandHandler(
    IApplicationDbContext context,
    IAuditService auditService,
    TimeProvider timeProvider,
    ICurrentAccess access,
    PendingFileDeletes pendingFiles
) : IRequestHandler<RemoveTenantAttachmentCommand, Result<TenantUpdatedDto>>
{
    public async Task<Result<TenantUpdatedDto>> Handle(
        RemoveTenantAttachmentCommand request,
        CancellationToken cancellationToken
    )
    {
        // Staff reach a Tenant only through an active link at the route Property.
        var tenant = await context
            .Tenants.Include(candidate => candidate.PropertyLinks)
            .Include(candidate => candidate.Attachments)
            .SingleOrDefaultAsync(
                candidate =>
                    candidate.Id == request.TenantId
                    && candidate.PropertyLinks.Any(link =>
                        link.PropertyId == request.PropertyId && link.EndedAt == null
                    ),
                cancellationToken
            );
        if (tenant is null)
        {
            return Result<TenantUpdatedDto>.Failure(
                ApplicationErrors.NotFound(
                    ResourceNames.Tenant,
                    request.TenantId,
                    AuditReasonCode.TargetNotFound
                )
            );
        }
        // A shared profile is the Owner's to change, files included.
        if (tenant.IsShared && !access.Property.HasGlobalAccess)
        {
            return Result<TenantUpdatedDto>.Failure(TenantErrors.OwnerOnly());
        }
        if (tenant.Version != request.Version)
        {
            return Result<TenantUpdatedDto>.Failure(
                ApplicationErrors.Concurrency(
                    denialReason: AuditReasonCode.TenantConcurrencyConflict
                )
            );
        }
        if (tenant.Attachments.All(attachment => attachment.Side != request.Side))
        {
            return Result<TenantUpdatedDto>.Failure(
                ApplicationErrors.NotFound(
                    ResourceNames.TenantAttachment,
                    tenant.Id,
                    AuditReasonCode.TargetNotFound
                )
            );
        }

        var removed = tenant.RemoveAttachment(request.Side, timeProvider.GetUtcNow());
        pendingFiles.AfterCommit(removed.BlobKey);
        context.TenantAttachments.Remove(removed);
        context.SetOriginalVersion(tenant, request.Version);
        auditService.StageSucceeded(
            AuditEventFactory.Succeeded(
                request.AuditOperation,
                access.AuditActor,
                tenant.Id,
                request.PropertyId,
                [TenantAuditDefinitions.Side.Change(null, request.Side)]
            )
        );
        // Saved here so the response carries the new version.
        await context.SaveChangesAsync(cancellationToken);
        return Result<TenantUpdatedDto>.Success(
            new TenantUpdatedDto(tenant.Id, request.PropertyId, tenant.Version)
        );
    }
}
