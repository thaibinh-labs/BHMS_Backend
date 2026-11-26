using AutoMapper;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Contracts.Commands.RemoveContractAttachment;

public sealed class RemoveContractAttachmentCommandHandler(
    IApplicationDbContext context,
    IMapper mapper,
    IAuditService auditService,
    ICurrentAccess access,
    PendingFileDeletes pendingFiles
) : IRequestHandler<RemoveContractAttachmentCommand, Result<ContractAttachmentDto>>
{
    public async Task<Result<ContractAttachmentDto>> Handle(
        RemoveContractAttachmentCommand request,
        CancellationToken cancellationToken
    )
    {
        var loaded = await ContractMutationAccess.LoadAsync(
            context,
            request.PropertyId,
            request.ContractId,
            cancellationToken,
            withParticipants: false
        );
        if (loaded.IsFailure)
        {
            return Result<ContractAttachmentDto>.Failure(loaded.Error);
        }
        if (!loaded.Value.AllowsFileChanges)
        {
            return Result<ContractAttachmentDto>.Failure(ContractErrors.Lifecycle());
        }
        var attachment = await context.ContractAttachments.SingleOrDefaultAsync(
            candidate =>
                candidate.Id == request.AttachmentId && candidate.ContractId == loaded.Value.Id,
            cancellationToken
        );
        if (attachment is null)
        {
            return Result<ContractAttachmentDto>.Failure(
                ApplicationErrors.NotFound(
                    ResourceNames.ContractAttachment,
                    request.AttachmentId,
                    AuditReasonCode.TargetNotFound
                )
            );
        }

        context.ContractAttachments.Remove(attachment);
        pendingFiles.AfterCommit(attachment.BlobKey);
        auditService.StageSucceeded(
            AuditEventFactory.Succeeded(
                request.AuditOperation,
                access.AuditActor,
                loaded.Value.Id,
                request.PropertyId,
                []
            )
        );
        // Saved here so the response carries the new version.
        await context.SaveChangesAsync(cancellationToken);
        return Result<ContractAttachmentDto>.Success(mapper.Map<ContractAttachmentDto>(attachment));
    }
}
