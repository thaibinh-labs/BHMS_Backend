using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Domain.Contracts;

namespace BHMS_Backend.Application.Contracts.Commands.RemoveContractAttachment;

public sealed class RemoveContractAttachmentCommandHandler(
    IApplicationDbContext context,
    IUser currentUser,
    IAccessService accessService,
    IAuditService auditService,
    IFileStore files,
    MutationExecutor mutations
) : IRequestHandler<RemoveContractAttachmentCommand, Result<ContractAttachmentDto>>
{
    public async Task<Result<ContractAttachmentDto>> Handle(
        RemoveContractAttachmentCommand request,
        CancellationToken cancellationToken
    )
    {
        if (currentUser.Id is not { } actorId)
        {
            return Result<ContractAttachmentDto>.Failure(ApplicationErrors.Unauthenticated());
        }
        string? removedKey = null;
        var execution = new MutationExecution<ContractAttachment, Result<ContractAttachmentDto>>(
            MutationProfile.Properties,
            MutateAsync,
            attachment =>
                Result<ContractAttachmentDto>.Success(
                    new ContractAttachmentDto(
                        attachment.Id,
                        attachment.ContentType,
                        attachment.Size,
                        attachment.UploadedAt
                    )
                )
        )
        {
            PrepareDenialAsync = MutationAudit.PrepareDenialAsync,
        };
        var result = await mutations.ExecuteAsync(execution, cancellationToken);
        if (result.IsSuccess && removedKey is not null)
        {
            // Committed: the row is gone, so the file is no longer referenced.
            await files.DeleteAfterCommitAsync([removedKey], cancellationToken);
        }

        return result;

        async Task<Result<ContractAttachment>> MutateAsync(
            MutationAttempt attempt,
            CancellationToken token
        )
        {
            removedKey = null;
            var access = await ContractMutationAccess.AuthorizeAsync(
                accessService,
                attempt,
                actorId,
                request,
                request.PropertyId,
                request.ContractId,
                Capabilities.ContractManage,
                token
            );
            if (access.IsFailure)
            {
                return Result<ContractAttachment>.Failure(access.Error);
            }
            var loaded = await ContractMutationAccess.LoadAsync(
                context,
                request.PropertyId,
                request.ContractId,
                token,
                withParticipants: false
            );
            if (loaded.IsFailure)
            {
                return Result<ContractAttachment>.Failure(loaded.Error);
            }
            if (!loaded.Value.AllowsFileChanges)
            {
                return Result<ContractAttachment>.Failure(ContractErrors.Lifecycle());
            }
            var attachment = await context.ContractAttachments.SingleOrDefaultAsync(
                candidate =>
                    candidate.Id == request.AttachmentId && candidate.ContractId == loaded.Value.Id,
                token
            );
            if (attachment is null)
            {
                return Result<ContractAttachment>.Failure(
                    ApplicationErrors.NotFound(
                        ResourceNames.ContractAttachment,
                        request.AttachmentId,
                        AuditReasonCode.TargetNotFound
                    )
                );
            }

            context.ContractAttachments.Remove(attachment);
            removedKey = attachment.BlobKey;
            auditService.StageSucceeded(
                AuditEventFactory.Succeeded(
                    request.AuditOperation,
                    attempt.AuditContext!.Actor,
                    loaded.Value.Id,
                    request.PropertyId,
                    []
                )
            );
            return Result<ContractAttachment>.Success(attachment);
        }
    }
}
