using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;

namespace BHMS_Backend.Application.Contracts.Queries.GetContractAttachment;

public sealed class GetContractAttachmentQueryHandler(
    IApplicationDbContext context,
    IFileStore files
) : IRequestHandler<GetContractAttachmentQuery, Result<ContractAttachmentFileDto>>
{
    public async Task<Result<ContractAttachmentFileDto>> Handle(
        GetContractAttachmentQuery request,
        CancellationToken cancellationToken
    )
    {
        // A missing Contract, one of another Property and a missing file share one 404.
        var attachment = await context
            .ContractAttachments.AsNoTracking()
            .Where(candidate =>
                candidate.Id == request.AttachmentId
                && candidate.ContractId == request.ContractId
                && context.Contracts.Any(contract =>
                    contract.Id == candidate.ContractId && contract.PropertyId == request.PropertyId
                )
            )
            .SingleOrDefaultAsync(cancellationToken);
        var content = attachment is null
            ? null
            : await files.OpenReadAsync(attachment.BlobKey, cancellationToken);
        if (attachment is null || content is null)
        {
            return Result<ContractAttachmentFileDto>.Failure(
                ApplicationErrors.NotFound(ResourceNames.ContractAttachment, request.AttachmentId)
            );
        }

        return Result<ContractAttachmentFileDto>.Success(
            new ContractAttachmentFileDto(content, attachment.ContentType, attachment.Size)
        );
    }
}
