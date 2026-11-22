using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Domain.Contracts;
using BHMS_Backend.Domain.Tenants;

namespace BHMS_Backend.Application.Tenants.Commands.EndTenantLink;

public sealed class EndTenantLinkCommandHandler(
    IApplicationDbContext context,
    IUser currentUser,
    IAccessService accessService,
    IAuditService auditService,
    TimeProvider timeProvider,
    MutationExecutor mutations
) : IRequestHandler<EndTenantLinkCommand, Result<TenantUpdatedDto>>
{
    public Task<Result<TenantUpdatedDto>> Handle(
        EndTenantLinkCommand request,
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

            // Only a Tenant with an active link at the route Property exists for this caller.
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
            if (tenant.Version != request.Version)
            {
                return attempt.RejectStaleRevision<Tenant>(
                    AuditReasonCode.TenantConcurrencyConflict
                );
            }
            if (tenant.ActiveLinkCount == 1)
            {
                return Result<Tenant>.Failure(TenantErrors.LastLink());
            }

            // A participant of an unfinished or running Contract here keeps the link (DEC-086).
            var inUse = await context
                .Contracts.AsNoTracking()
                .Where(contract =>
                    contract.PropertyId == request.PropertyId
                    && (
                        contract.Status == ContractStatus.Draft
                        || contract.Status == ContractStatus.PendingSignature
                        || contract.Status == ContractStatus.Active
                    )
                    && (
                        contract.Members.Any(member => member.TenantId == tenant.Id)
                        || contract.Occupancies.Any(occupancy => occupancy.TenantId == tenant.Id)
                    )
                )
                .AnyAsync(token);
            if (inUse)
            {
                return Result<Tenant>.Failure(TenantErrors.InUse());
            }

            tenant.EndLink(request.PropertyId, timeProvider.GetUtcNow());
            context.SetOriginalTenantVersion(tenant, request.Version);
            auditService.StageSucceeded(
                AuditEventFactory.Succeeded(
                    request.AuditOperation,
                    attempt.AuditContext.Actor,
                    tenant.Id,
                    request.PropertyId,
                    [],
                    businessReason: string.IsNullOrWhiteSpace(request.Reason)
                        ? null
                        : request.Reason.Trim()
                )
            );
            return Result<Tenant>.Success(tenant);
        }
    }
}
