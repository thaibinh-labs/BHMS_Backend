using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Domain.Contracts;
using BHMS_Backend.Domain.Properties;
using BHMS_Backend.Domain.Tenants;

namespace BHMS_Backend.Application.Contracts;

/// <summary>What the Contract handlers share: access inside the transaction, loading, and rules.</summary>
internal static class ContractMutationAccess
{
    /// <summary>Captures the audit context and checks the capability at the route Property.</summary>
    internal static async Task<Result<PropertyAccess>> AuthorizeAsync(
        IAccessService accessService,
        MutationAttempt attempt,
        Guid actorId,
        IAuditedRequest request,
        Guid propertyId,
        Guid? resourceId,
        string capability,
        CancellationToken token
    )
    {
        MutationAudit.Capture(
            attempt,
            request,
            new AuditActorSnapshot(AuditActorKind.User, actorId, [], []),
            resourceId,
            propertyId
        );
        // Recheck access inside the transaction, as the Property hierarchy writes do.
        var access = await accessService.GetPropertyAccessAsync(actorId, propertyId, token);
        if (access.IsFailure)
        {
            return access;
        }
        attempt.AuditContext = attempt.AuditContext! with
        {
            Actor = access.Value.ToAuditActor(actorId),
        };
        return access.Value.EffectiveCapabilities.Contains(capability)
            ? access
            : Result<PropertyAccess>.Failure(
                ApplicationErrors.Forbidden(AuditReasonCode.MissingCapability)
            );
    }

    /// <summary>The Contract tracked, with its members, found only under the route Property.</summary>
    internal static async Task<Result<Contract>> LoadAsync(
        IApplicationDbContext context,
        Guid propertyId,
        Guid contractId,
        CancellationToken token,
        bool withParticipants = true
    )
    {
        var query = withParticipants
            ? context
                .Contracts.Include(candidate => candidate.Members)
                .Include(candidate => candidate.Occupancies)
            : context.Contracts.AsQueryable();
        var contract = await query.SingleOrDefaultAsync(
            candidate => candidate.Id == contractId && candidate.PropertyId == propertyId,
            token
        );
        return contract is null
            ? Result<Contract>.Failure(
                ApplicationErrors.NotFound(
                    ResourceNames.Contract,
                    contractId,
                    AuditReasonCode.TargetNotFound
                )
            )
            : Result<Contract>.Success(contract);
    }

    /// <summary>A deposit that is not voided locks rent, agreed deposit, Room and participants.</summary>
    internal static Task<bool> HasLiveDepositAsync(
        IApplicationDbContext context,
        Guid contractId,
        CancellationToken token
    ) =>
        context.ContractDeposits.AnyAsync(
            deposit => deposit.ContractId == contractId && deposit.Status != DepositStatus.Voided,
            token
        );

    /// <summary>The Room must be in the Property and not inactive (BR-CONTRACT-002).</summary>
    internal static async Task<Result<Room>> LoadRentableRoomAsync(
        IApplicationDbContext context,
        Guid propertyId,
        Guid roomId,
        CancellationToken token
    )
    {
        var room = await context
            .Rooms.AsNoTracking()
            .SingleOrDefaultAsync(
                candidate => candidate.Id == roomId && candidate.PropertyId == propertyId,
                token
            );
        if (room is null)
        {
            return Result<Room>.Failure(
                ApplicationErrors.NotFound(
                    ResourceNames.Room,
                    roomId,
                    AuditReasonCode.TargetNotFound
                )
            );
        }
        return room.Status == RoomStatus.Inactive
            ? Result<Room>.Failure(ContractErrors.RoomInactive())
            : Result<Room>.Success(room);
    }

    /// <summary>
    /// The primary holder is an active Tenant with an active link at the Property and a way to be
    /// reached (BR-OCC-004, DEC-086).
    /// </summary>
    internal static async Task<Result> CheckHolderAsync(
        IApplicationDbContext context,
        Guid propertyId,
        Guid tenantId,
        CancellationToken token
    )
    {
        var eligible = await context
            .Tenants.AsNoTracking()
            .AnyAsync(
                tenant =>
                    tenant.Id == tenantId
                    && tenant.Status == TenantStatus.Active
                    && (tenant.NormalizedPhone != null || tenant.Email != null)
                    && context.TenantPropertyLinks.Any(link =>
                        link.TenantId == tenant.Id
                        && link.PropertyId == propertyId
                        && link.EndedAt == null
                    ),
                token
            );
        return eligible ? Result.Success() : Result.Failure(ContractErrors.HolderNotEligible());
    }
}
