using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Files;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Tenants.Auditing;
using BHMS_Backend.Application.Tenants.Messages;

namespace BHMS_Backend.Application.Tenants.Commands.SetTenantAttachment;

public sealed class SetTenantAttachmentCommandHandler(
    IApplicationDbContext context,
    IAuditService auditService,
    IFileStore files,
    TimeProvider timeProvider,
    ICurrentAccess access,
    PendingFileDeletes pendingFiles
) : IRequestHandler<SetTenantAttachmentCommand, Result<TenantUpdatedDto>>
{
    public async Task<Result<TenantUpdatedDto>> Handle(
        SetTenantAttachmentCommand request,
        CancellationToken cancellationToken
    )
    {
        // The first bytes decide the type. The client's content type and name are ignored.
        var header = new byte[FileFormat.HeaderLength];
        var read = await request.Content.ReadAtLeastAsync(
            header,
            header.Length,
            throwOnEndOfStream: false,
            cancellationToken
        );
        if (FileFormat.Detect(header.AsSpan(0, read)) is not { } contentType)
        {
            return Result<TenantUpdatedDto>.Failure(
                ApplicationErrors.Validation(TenantFields.File, TenantMessages.FileTypeNotSupported)
            );
        }
        request.Content.Position = 0;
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
        if (tenant.IdentityDocument is null)
        {
            return Result<TenantUpdatedDto>.Failure(TenantErrors.NoIdentityDocument());
        }

        // The file is written first: a crash after this leaves an unreferenced file, never a
        // row pointing at a missing one.
        var blobKey = $"tenants/{tenant.Id:N}/{request.Side}/{Guid.NewGuid():N}";
        request.Content.Position = 0;
        await files.SaveAsync(blobKey, request.Content, contentType, cancellationToken);
        pendingFiles.AfterRollback(blobKey);
        var attachment = tenant.SetAttachment(
            request.Side,
            contentType,
            request.Length,
            blobKey,
            timeProvider.GetUtcNow(),
            out var replacedKey
        );
        if (replacedKey is null)
        {
            // Added explicitly: a row with a preset key found through the Tenant reads as existing.
            context.TenantAttachments.Add(attachment);
        }
        else
        {
            // The old file is unreferenced once this commits.
            pendingFiles.AfterCommit(replacedKey);
        }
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
