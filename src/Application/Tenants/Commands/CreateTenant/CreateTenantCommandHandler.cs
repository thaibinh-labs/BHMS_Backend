using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Tenants.Auditing;
using BHMS_Backend.Domain.Tenants;

namespace BHMS_Backend.Application.Tenants.Commands.CreateTenant;

public sealed class CreateTenantCommandHandler(
    IApplicationDbContext context,
    IAuditService auditService,
    TimeProvider timeProvider,
    ICurrentAccess access
) : IRequestHandler<CreateTenantCommand, Result<TenantCreatedDto>>
{
    public async Task<Result<TenantCreatedDto>> Handle(
        CreateTenantCommand request,
        CancellationToken cancellationToken
    )
    {
        var contact = request.EmergencyContact is { } emergency
            ? EmergencyContact.Create(
                emergency.Name,
                emergency.Relationship,
                emergency.Phone,
                emergency.Email
            )
            : null;
        var document = request.IdentityDocument is { } identity
            ? IdentityDocument.Create(
                identity.Type,
                identity.Number,
                identity.IssueDate,
                identity.IssuePlace
            )
            : null;
        var tenant = Tenant.Create(
            request.PropertyId,
            new TenantProfile(
                request.FullName,
                request.Phone,
                request.Email,
                request.Gender,
                request.DateOfBirth,
                request.PermanentAddress,
                request.Occupation,
                request.WorkplaceOrSchool,
                request.Note
            ),
            contact,
            document,
            timeProvider.GetUtcNow()
        );
        context.Tenants.Add(tenant);
        auditService.StageSucceeded(
            AuditEventFactory.Succeeded(
                request.AuditOperation,
                access.AuditActor,
                tenant.Id,
                request.PropertyId,
                [TenantAuditDefinitions.HasIdentityDocument.Change(null, document is not null)]
            )
        );
        // Saved here so the response carries the new version.
        await context.SaveChangesAsync(cancellationToken);
        return Result<TenantCreatedDto>.Success(
            new TenantCreatedDto(tenant.Id, request.PropertyId, tenant.Version)
        );
    }
}
