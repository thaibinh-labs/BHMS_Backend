using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Domain.Properties;
using BHMS_Backend.Domain.Tenants;

namespace BHMS_Backend.Application.Tenants.Commands.DeactivateTenant;

public sealed class DeactivateTenantCommandHandler(
    IApplicationDbContext context,
    IUser currentUser,
    IAccessService accessService,
    IAuditService auditService,
    TimeProvider timeProvider,
    MutationExecutor mutations
) : IRequestHandler<DeactivateTenantCommand, Result<TenantUpdatedDto>>
{
    public Task<Result<TenantUpdatedDto>> Handle(
        DeactivateTenantCommand request,
        CancellationToken cancellationToken
    )
    {
        if (currentUser.Id is not { } actorId)
        {
            return Task.FromResult(
                Result<TenantUpdatedDto>.Failure(ApplicationErrors.Unauthenticated())
            );
        }
        var execution = new MutationExecution<Tenant, Result<TenantUpdatedDto>>(
            MutationProfile.Properties,
            MutateAsync,
            tenant =>
                Result<TenantUpdatedDto>.Success(
                    new TenantUpdatedDto(tenant.Id, request.PropertyId, tenant.Version)
                )
        )
        {
            PrepareDenialAsync = MutationAudit.PrepareDenialAsync,
        };
        return mutations.ExecuteAsync(execution, cancellationToken);

        async Task<Result<Tenant>> MutateAsync(MutationAttempt attempt, CancellationToken token)
        {
            MutationAudit.Capture(
                attempt,
                request,
                new AuditActorSnapshot(AuditActorKind.User, actorId, [], []),
                request.TenantId,
                request.PropertyId
            );
            // Recheck access inside the transaction, as create does.
            var access = await accessService.GetPropertyAccessAsync(
                actorId,
                request.PropertyId,
                token
            );
            if (access.IsFailure)
            {
                return Result<Tenant>.Failure(access.Error);
            }
            attempt.AuditContext = attempt.AuditContext! with
            {
                Actor = access.Value.ToAuditActor(actorId),
            };
            if (!access.Value.EffectiveCapabilities.Contains(Capabilities.TenantManage))
            {
                return Result<Tenant>.Failure(
                    ApplicationErrors.Forbidden(AuditReasonCode.MissingCapability)
                );
            }

            // Staff reach a Tenant only through an active link at the route Property.
            var tenant = await context
                .Tenants.Include(candidate => candidate.PropertyLinks)
                .SingleOrDefaultAsync(
                    candidate =>
                        candidate.Id == request.TenantId
                        && candidate.PropertyLinks.Any(link =>
                            link.PropertyId == request.PropertyId && link.EndedAt == null
                        ),
                    token
                );
            if (tenant is null)
            {
                return Result<Tenant>.Failure(
                    ApplicationErrors.NotFound(
                        ResourceNames.Tenant,
                        request.TenantId,
                        AuditReasonCode.TargetNotFound
                    )
                );
            }
            // A shared profile is the Owner's to change, its status included.
            if (tenant.IsShared && !access.Value.HasGlobalAccess)
            {
                return Result<Tenant>.Failure(TenantErrors.OwnerOnly());
            }
            if (tenant.Version != request.Version)
            {
                return attempt.RejectStaleRevision<Tenant>(
                    AuditReasonCode.TenantConcurrencyConflict
                );
            }
            if (tenant.Status == TenantStatus.Inactive)
            {
                // Already inactive: no second effect and no second audit.
                return Result<Tenant>.Success(tenant);
            }
            // Wherever the Contract is, an active role keeps the Tenant active.
            if (await TenantContractGuards.HasActiveRoleAsync(context, tenant.Id, token))
            {
                return Result<Tenant>.Failure(TenantErrors.HasActiveRole());
            }

            if (tenant.Deactivate(timeProvider.GetUtcNow()) != LifecycleTransitionOutcome.Succeeded)
            {
                return Result<Tenant>.Success(tenant);
            }
            context.SetOriginalTenantVersion(tenant, request.Version);
            auditService.StageSucceeded(
                AuditEventFactory.Succeeded(
                    request.AuditOperation,
                    attempt.AuditContext.Actor,
                    tenant.Id,
                    request.PropertyId,
                    [],
                    businessReason: request.Reason.Trim()
                )
            );
            return Result<Tenant>.Success(tenant);
        }
    }
}
