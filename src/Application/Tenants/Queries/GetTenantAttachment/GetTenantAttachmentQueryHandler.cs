using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;

namespace BHMS_Backend.Application.Tenants.Queries.GetTenantAttachment;

public sealed class GetTenantAttachmentQueryHandler(IApplicationDbContext context, IFileStore files)
    : IRequestHandler<GetTenantAttachmentQuery, Result<TenantAttachmentFileDto>>
{
    public async Task<Result<TenantAttachmentFileDto>> Handle(
        GetTenantAttachmentQuery request,
        CancellationToken cancellationToken
    )
    {
        // Missing and not-readable Tenants share one 404, and so does a side with no file.
        var attachment = await context
            .Tenants.AsNoTracking()
            .Where(TenantQueries.ActiveAt(request.PropertyId))
            .Where(tenant => tenant.Id == request.TenantId)
            .SelectMany(tenant => tenant.Attachments)
            .Where(candidate => candidate.Side == request.Side)
            .SingleOrDefaultAsync(cancellationToken);
        var content = attachment is null
            ? null
            : await files.OpenReadAsync(attachment.BlobKey, cancellationToken);
        if (attachment is null || content is null)
        {
            return Result<TenantAttachmentFileDto>.Failure(
                ApplicationErrors.NotFound(ResourceNames.TenantAttachment, request.TenantId)
            );
        }

        return Result<TenantAttachmentFileDto>.Success(
            new TenantAttachmentFileDto(content, attachment.ContentType, attachment.Size)
        );
    }
}
