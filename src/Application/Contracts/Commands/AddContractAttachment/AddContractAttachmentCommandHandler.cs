using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Files;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Domain.Contracts;

namespace BHMS_Backend.Application.Contracts.Commands.AddContractAttachment;

public sealed class AddContractAttachmentCommandHandler(
    IApplicationDbContext context,
    IUser currentUser,
    IAccessService accessService,
    IAuditService auditService,
    IFileStore files,
    TimeProvider timeProvider,
    MutationExecutor mutations
) : IRequestHandler<AddContractAttachmentCommand, Result<ContractAttachmentDto>>
{
    public async Task<Result<ContractAttachmentDto>> Handle(
        AddContractAttachmentCommand request,
        CancellationToken cancellationToken
    )
    {
        if (currentUser.Id is not { } actorId)
        {
            return Result<ContractAttachmentDto>.Failure(ApplicationErrors.Unauthenticated());
        }
        if (request.Length < 1)
        {
            return Result<ContractAttachmentDto>.Failure(ContractErrors.FileEmpty());
        }
        if (request.Length > ContractAttachment.MaxSize)
        {
            return Result<ContractAttachmentDto>.Failure(ContractErrors.FileTooLarge());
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
            return Result<ContractAttachmentDto>.Failure(ContractErrors.FileTypeNotSupported());
        }
        request.Content.Position = 0;

        string? storedKey = null;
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
        if (result.IsFailure && storedKey is not null)
        {
            // Nothing points at the file now, so it is removed rather than left behind.
            await files.DeleteAfterCommitAsync([storedKey], cancellationToken);
        }

        return result;

        async Task<Result<ContractAttachment>> MutateAsync(
            MutationAttempt attempt,
            CancellationToken token
        )
        {
            storedKey = null;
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
            var count = await context.ContractAttachments.CountAsync(
                candidate => candidate.ContractId == loaded.Value.Id,
                token
            );
            if (count >= ContractAttachment.MaxPerContract)
            {
                return Result<ContractAttachment>.Failure(ContractErrors.TooManyFiles());
            }

            // The file is written first: a crash after this leaves an unreferenced file, never a
            // row pointing at a missing one. A retried attempt writes a new key.
            var blobKey = $"contracts/{loaded.Value.Id:N}/{Guid.NewGuid():N}";
            request.Content.Position = 0;
            await files.SaveAsync(blobKey, request.Content, contentType, token);
            storedKey = blobKey;
            var attachment = ContractAttachment.Create(
                loaded.Value.Id,
                contentType,
                request.Length,
                blobKey,
                timeProvider.GetUtcNow()
            );
            context.ContractAttachments.Add(attachment);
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
