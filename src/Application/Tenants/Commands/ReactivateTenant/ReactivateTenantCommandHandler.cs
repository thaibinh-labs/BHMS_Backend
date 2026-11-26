using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Tenants.Commands.ReactivateTenant;

public sealed class ReactivateTenantCommandHandler(
    IApplicationDbContext context,
    IAuditService auditService,
    TimeProvider timeProvider,
    ICurrentAccess access
) : IRequestHandler<ReactivateTenantCommand, Result<TenantUpdatedDto>>
{
    public async Task<Result<TenantUpdatedDto>> Handle(
        ReactivateTenantCommand request,
        CancellationToken cancellationToken
    )
    {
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
        if (tenant.Reactivate(timeProvider.GetUtcNow()) != LifecycleTransitionOutcome.Succeeded)
        {
            // Already active: no second effect and no second audit.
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
