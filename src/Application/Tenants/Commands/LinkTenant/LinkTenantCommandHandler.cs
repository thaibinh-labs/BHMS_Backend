using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Domain.Tenants;

namespace BHMS_Backend.Application.Tenants.Commands.LinkTenant;

public sealed class LinkTenantCommandHandler(
    IApplicationDbContext context,
    IUser currentUser,
    IAccessService accessService,
    IAuditService auditService,
    TimeProvider timeProvider,
    MutationExecutor mutations
) : IRequestHandler<LinkTenantCommand, Result<TenantUpdatedDto>>
{
    public Task<Result<TenantUpdatedDto>> Handle(
        LinkTenantCommand request,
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
            if (
                !access.Value.EffectiveCapabilities.Contains(Capabilities.TenantManage)
                || !access.Value.HasGlobalAccess
            )
            {
                return Result<Tenant>.Failure(
                    ApplicationErrors.Forbidden(AuditReasonCode.MissingCapability)
                );
            }

            // The Owner reaches a Tenant anywhere in the scope, not only at the route Property.
            var tenant = await context
                .Tenants.Include(candidate => candidate.PropertyLinks)
                .SingleOrDefaultAsync(candidate => candidate.Id == request.TenantId, token);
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
            if (tenant.Version != request.Version)
            {
                return attempt.RejectStaleRevision<Tenant>(
                    AuditReasonCode.TenantConcurrencyConflict
                );
            }
            if (tenant.HasActiveLinkAt(request.PropertyId))
            {
                return Result<Tenant>.Failure(TenantErrors.AlreadyLinked());
            }

            var link = tenant.LinkToProperty(request.PropertyId, timeProvider.GetUtcNow());
            // Added explicitly: a link with a preset key found through the Tenant reads as existing.
            context.TenantPropertyLinks.Add(link);
            context.SetOriginalTenantVersion(tenant, request.Version);
            auditService.StageSucceeded(
                AuditEventFactory.Succeeded(
                    request.AuditOperation,
                    attempt.AuditContext.Actor,
                    tenant.Id,
                    request.PropertyId,
                    []
                )
            );
            return Result<Tenant>.Success(tenant);
        }
    }
}
