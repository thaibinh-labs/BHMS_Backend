using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Files;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Tenants.Auditing;
using BHMS_Backend.Application.Tenants.Messages;
using BHMS_Backend.Domain.Tenants;

namespace BHMS_Backend.Application.Tenants.Commands.SetTenantAttachment;

public sealed class SetTenantAttachmentCommandHandler(
    IApplicationDbContext context,
    IUser currentUser,
    IAccessService accessService,
    IAuditService auditService,
    IFileStore files,
    TimeProvider timeProvider,
    MutationExecutor mutations
) : IRequestHandler<SetTenantAttachmentCommand, Result<TenantUpdatedDto>>
{
    public async Task<Result<TenantUpdatedDto>> Handle(
        SetTenantAttachmentCommand request,
        CancellationToken cancellationToken
    )
    {
        if (currentUser.Id is not { } actorId)
        {
            return Result<TenantUpdatedDto>.Failure(ApplicationErrors.Unauthenticated());
        }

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

        string? replacedKey = null;
        var execution = new MutationExecution<Tenant, Result<TenantUpdatedDto>>(
            MutationProfile.Properties,
            MutateAsync,
            tenant =>
                Result<TenantUpdatedDto>.Success(
                    new TenantUpdatedDto(tenant.Id, request.PropertyId, tenant.Version)
                )
        )
        {
            PrepareDenialAsync = MutationAudit.PrepareDenialAsync,
        };
        var result = await mutations.ExecuteAsync(execution, cancellationToken);
        if (result.IsSuccess && replacedKey is not null)
        {
            // Committed: the old file is no longer referenced.
            await files.DeleteAfterCommitAsync([replacedKey], cancellationToken);
        }

        return result;

        async Task<Result<Tenant>> MutateAsync(MutationAttempt attempt, CancellationToken token)
        {
            MutationAudit.Capture(
                attempt,
                request,
                new AuditActorSnapshot(AuditActorKind.User, actorId, [], []),
                request.TenantId,
                request.PropertyId
            );
            // Recheck access inside the transaction, as create does.
            var access = await accessService.GetPropertyAccessAsync(
                actorId,
                request.PropertyId,
                token
            );
            if (access.IsFailure)
            {
                return Result<Tenant>.Failure(access.Error);
            }
            attempt.AuditContext = attempt.AuditContext! with
            {
                Actor = access.Value.ToAuditActor(actorId),
            };
            var capabilities = access.Value.EffectiveCapabilities;
            if (
                !capabilities.Contains(Capabilities.TenantManage)
                || !capabilities.Contains(Capabilities.TenantSensitiveRead)
            )
            {
                return Result<Tenant>.Failure(
                    ApplicationErrors.Forbidden(AuditReasonCode.MissingCapability)
                );
            }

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
                    token
                );
            if (tenant is null)
            {
                return Result<Tenant>.Failure(
                    ApplicationErrors.NotFound(
                        ResourceNames.Tenant,
                        request.TenantId,
                        AuditReasonCode.TargetNotFound
                    )
                );
            }
            // A shared profile is the Owner's to change, files included.
            if (tenant.IsShared && !access.Value.HasGlobalAccess)
            {
                return Result<Tenant>.Failure(TenantErrors.OwnerOnly());
            }
            if (tenant.Version != request.Version)
            {
                return attempt.RejectStaleRevision<Tenant>(
                    AuditReasonCode.TenantConcurrencyConflict
                );
            }
            if (tenant.IdentityDocument is null)
            {
                return Result<Tenant>.Failure(TenantErrors.NoIdentityDocument());
            }

            // The file is written first: a crash after this leaves an unreferenced file, never a
            // row pointing at a missing one. A retried attempt writes a new key.
            var blobKey = $"tenants/{tenant.Id:N}/{request.Side}/{Guid.NewGuid():N}";
            request.Content.Position = 0;
            await files.SaveAsync(blobKey, request.Content, contentType, token);
            var attachment = tenant.SetAttachment(
                request.Side,
                contentType,
                request.Length,
                blobKey,
                timeProvider.GetUtcNow(),
                out replacedKey
            );
            if (replacedKey is null)
            {
                // Added explicitly: a row with a preset key found through the Tenant reads as existing.
                context.TenantAttachments.Add(attachment);
            }
            context.SetOriginalTenantVersion(tenant, request.Version);
            auditService.StageSucceeded(
                AuditEventFactory.Succeeded(
                    request.AuditOperation,
                    attempt.AuditContext.Actor,
                    tenant.Id,
                    request.PropertyId,
                    [TenantAuditDefinitions.Side.Change(null, request.Side)]
                )
            );
            return Result<Tenant>.Success(tenant);
        }
    }
}
