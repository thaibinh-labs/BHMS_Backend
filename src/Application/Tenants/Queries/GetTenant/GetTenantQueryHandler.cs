using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Domain.Tenants;

namespace BHMS_Backend.Application.Tenants.Queries.GetTenant;

public sealed class GetTenantQueryHandler(
    IApplicationDbContext context,
    IUser currentUser,
    IAccessService accessService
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
        var contact = tenant.EmergencyContact;
        var document = tenant.IdentityDocument;
        return Result<TenantDto>.Success(
            new TenantDto(
                tenant.Id,
                request.PropertyId,
                tenant.Status.ToCanonicalValue(),
                tenant.Version,
                tenant.Created,
                tenant.FullName,
                tenant.Phone,
                tenant.Email,
                tenant.Gender,
                tenant.Occupation,
                tenant.WorkplaceOrSchool,
                tenant.Note,
                contact is null
                    ? null
                    : new EmergencyContactDto(
                        contact.Name,
                        contact.Relationship,
                        contact.Phone,
                        contact.Email
                    ),
                sensitive,
                sensitive ? tenant.DateOfBirth : null,
                sensitive ? tenant.PermanentAddress : null,
                sensitive && document is not null
                    ? new IdentityDocumentDto(
                        document.Type,
                        document.Number,
                        document.IssueDate,
                        document.IssuePlace
                    )
                    : null
            )
        );
    }
}
