using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Domain.Properties;
using BHMS_Backend.Domain.Tenants;

namespace BHMS_Backend.Application.Tenants.Commands.DeactivateTenant;

public sealed class DeactivateTenantCommandHandler(
    IApplicationDbContext context,
    IAuditService auditService,
    TimeProvider timeProvider,
    ICurrentAccess access
) : IRequestHandler<DeactivateTenantCommand, Result<TenantUpdatedDto>>
{
    public async Task<Result<TenantUpdatedDto>> Handle(
        DeactivateTenantCommand request,
        CancellationToken cancellationToken
    )
    {
        // Staff reach a Tenant only through an active link at the route Property.
        var tenant = await context
            .Tenants.Include(candidate => candidate.PropertyLinks)
            .SingleOrDefaultAsync(
                candidate =>
                    candidate.Id == request.TenantId
                    && candidate.PropertyLinks.Any(link =>
                        link.PropertyId == request.PropertyId && link.EndedAt == null
                    ),
                cancellationToken
            );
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
        // A shared profile is the Owner's to change, its status included.
        if (tenant.IsShared && !access.Property.HasGlobalAccess)
        {
            return Result<TenantUpdatedDto>.Failure(TenantErrors.OwnerOnly());
        }
        if (tenant.Version != request.Version)
        {
            return Result<TenantUpdatedDto>.Failure(
                ApplicationErrors.Concurrency(
                    denialReason: AuditReasonCode.TenantConcurrencyConflict
                )
            );
        }
        if (tenant.Status == TenantStatus.Inactive)
        {
            // Already inactive: no second effect and no second audit.
            // Saved here so the response carries the new version.
            await context.SaveChangesAsync(cancellationToken);
            return Result<TenantUpdatedDto>.Success(
                new TenantUpdatedDto(tenant.Id, request.PropertyId, tenant.Version)
            );
        }
        // Wherever the Contract is, an active role keeps the Tenant active.
        if (await TenantContractGuards.HasActiveRoleAsync(context, tenant.Id, cancellationToken))
        {
            return Result<TenantUpdatedDto>.Failure(TenantErrors.HasActiveRole());
        }

        if (tenant.Deactivate(timeProvider.GetUtcNow()) != LifecycleTransitionOutcome.Succeeded)
        {
            // Saved here so the response carries the new version.
            await context.SaveChangesAsync(cancellationToken);
            return Result<TenantUpdatedDto>.Success(
                new TenantUpdatedDto(tenant.Id, request.PropertyId, tenant.Version)
            );
        }
        context.SetOriginalVersion(tenant, request.Version);
        auditService.StageSucceeded(
            AuditEventFactory.Succeeded(
                request.AuditOperation,
                access.AuditActor,
                tenant.Id,
                request.PropertyId,
                [],
                businessReason: request.Reason.Trim()
            )
        );
        // Saved here so the response carries the new version.
        await context.SaveChangesAsync(cancellationToken);
        return Result<TenantUpdatedDto>.Success(
            new TenantUpdatedDto(tenant.Id, request.PropertyId, tenant.Version)
        );
    }
}
