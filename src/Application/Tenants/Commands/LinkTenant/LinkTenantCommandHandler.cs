using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Tenants.Commands.LinkTenant;

public sealed class LinkTenantCommandHandler(
    IApplicationDbContext context,
    IAuditService auditService,
    TimeProvider timeProvider,
    ICurrentAccess access
) : IRequestHandler<LinkTenantCommand, Result<TenantUpdatedDto>>
{
    public async Task<Result<TenantUpdatedDto>> Handle(
        LinkTenantCommand request,
        CancellationToken cancellationToken
    )
    {
        // Linking reaches a Tenant anywhere, so only global access may link.
        if (!access.Property.HasGlobalAccess)
        {
            return Result<TenantUpdatedDto>.Failure(
                ApplicationErrors.Forbidden(AuditReasonCode.MissingCapability)
            );
        }

        // The Owner reaches a Tenant anywhere in the scope, not only at the route Property.
        var tenant = await context
            .Tenants.Include(candidate => candidate.PropertyLinks)
            .SingleOrDefaultAsync(candidate => candidate.Id == request.TenantId, cancellationToken);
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
        if (tenant.Version != request.Version)
        {
            return Result<TenantUpdatedDto>.Failure(
                ApplicationErrors.Concurrency(
                    denialReason: AuditReasonCode.TenantConcurrencyConflict
                )
            );
        }
        if (tenant.HasActiveLinkAt(request.PropertyId))
        {
            return Result<TenantUpdatedDto>.Failure(TenantErrors.AlreadyLinked());
        }

        var link = tenant.LinkToProperty(request.PropertyId, timeProvider.GetUtcNow());
        // Added explicitly: a link with a preset key found through the Tenant reads as existing.
        context.TenantPropertyLinks.Add(link);
        context.SetOriginalVersion(tenant, request.Version);
        auditService.StageSucceeded(
            AuditEventFactory.Succeeded(
                request.AuditOperation,
                access.AuditActor,
                tenant.Id,
                request.PropertyId,
                []
            )
        );
        // Saved here so the response carries the new version.
        await context.SaveChangesAsync(cancellationToken);
        return Result<TenantUpdatedDto>.Success(
            new TenantUpdatedDto(tenant.Id, request.PropertyId, tenant.Version)
        );
    }
}
