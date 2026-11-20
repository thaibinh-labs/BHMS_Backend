using AutoMapper;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Domain.Tenants;

namespace BHMS_Backend.Application.Tenants.Queries.GetTenant;

public sealed class GetTenantQueryHandler(
    IApplicationDbContext context,
    IUser currentUser,
    IAccessService accessService,
    IMapper mapper
) : IRequestHandler<GetTenantQuery, Result<TenantDto>>
{
    public async Task<Result<TenantDto>> Handle(
        GetTenantQuery request,
        CancellationToken cancellationToken
    )
    {
        if (currentUser.Id is not { } userId)
        {
            return Result<TenantDto>.Failure(ApplicationErrors.Unauthenticated());
        }
        var access = await accessService.GetPropertyAccessAsync(
            userId,
            request.PropertyId,
            cancellationToken
        );
        if (access.IsFailure)
        {
            return Result<TenantDto>.Failure(access.Error);
        }
        // Missing and not-readable Tenants share one 404.
        var tenant = await TenantReadAccess
            .Readable(context, request.PropertyId)
            .Include(candidate => candidate.PropertyLinks)
            .Include(candidate => candidate.Attachments)
            .SingleOrDefaultAsync(candidate => candidate.Id == request.TenantId, cancellationToken);
        if (tenant is null)
        {
            return Result<TenantDto>.Failure(
                ApplicationErrors.NotFound(ResourceNames.Tenant, request.TenantId)
            );
        }
        var sensitive = access.Value.EffectiveCapabilities.Contains(
            Capabilities.TenantSensitiveRead
        );
        return Result<TenantDto>.Success(
            new TenantDto(
                tenant.Id,
                request.PropertyId,
                tenant.Status.ToCanonicalValue(),
                tenant.Version,
                tenant.Created,
                tenant.IsShared,
                tenant.FullName,
                tenant.Phone,
                tenant.Email,
                tenant.Gender,
                tenant.Occupation,
                tenant.WorkplaceOrSchool,
                tenant.Note,
                mapper.Map<EmergencyContactDto?>(tenant.EmergencyContact),
                sensitive,
                sensitive ? tenant.DateOfBirth : null,
                sensitive ? tenant.PermanentAddress : null,
                // Sensitive values are chosen here, never in a mapping profile.
                sensitive ? mapper.Map<IdentityDocumentDto?>(tenant.IdentityDocument) : null,
                sensitive
                    ? tenant
                        .Attachments.OrderBy(attachment => attachment.Side)
                        .Select(attachment => new TenantAttachmentDto(
                            attachment.Side,
                            attachment.ContentType,
                            attachment.Size
                        ))
                        .ToList()
                    : null
            )
        );
    }
}
