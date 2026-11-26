using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Domain.Contracts;

namespace BHMS_Backend.Application.Tenants.Commands.EndTenantLink;

public sealed class EndTenantLinkCommandHandler(
    IApplicationDbContext context,
    IAuditService auditService,
    TimeProvider timeProvider,
    ICurrentAccess access
) : IRequestHandler<EndTenantLinkCommand, Result<TenantUpdatedDto>>
{
    public async Task<Result<TenantUpdatedDto>> Handle(
        EndTenantLinkCommand request,
        CancellationToken cancellationToken
    )
    {
        // Only a Tenant with an active link at the route Property exists for this caller.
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
        if (tenant.Version != request.Version)
        {
            return Result<TenantUpdatedDto>.Failure(
                ApplicationErrors.Concurrency(
                    denialReason: AuditReasonCode.TenantConcurrencyConflict
                )
            );
        }
        if (tenant.ActiveLinkCount == 1)
        {
            return Result<TenantUpdatedDto>.Failure(TenantErrors.LastLink());
        }

        // A participant of an unfinished or running Contract here keeps the link.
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
            .AnyAsync(cancellationToken);
        if (inUse)
        {
            return Result<TenantUpdatedDto>.Failure(TenantErrors.InUse());
        }

        tenant.EndLink(request.PropertyId, timeProvider.GetUtcNow());
        context.SetOriginalVersion(tenant, request.Version);
        auditService.StageSucceeded(
            AuditEventFactory.Succeeded(
                request.AuditOperation,
                access.AuditActor,
                tenant.Id,
                request.PropertyId,
                [],
                businessReason: string.IsNullOrWhiteSpace(request.Reason)
                    ? null
                    : request.Reason.Trim()
            )
        );
        // Saved here so the response carries the new version.
        await context.SaveChangesAsync(cancellationToken);
        return Result<TenantUpdatedDto>.Success(
            new TenantUpdatedDto(tenant.Id, request.PropertyId, tenant.Version)
        );
    }
}
