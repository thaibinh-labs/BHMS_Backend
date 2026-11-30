using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Tenants;
using BHMS_Backend.Domain.Contracts;
using BHMS_Backend.Domain.Properties;
using BHMS_Backend.Domain.Tenants;

namespace BHMS_Backend.Application.Contracts;

/// <summary>Business checks shared by the Contract commands.</summary>
internal static class ContractRules
{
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

    /// <summary>The Room must be in the Property and not inactive.</summary>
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
    /// reached.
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
            .Where(TenantQueries.ActiveAt(propertyId))
            .AnyAsync(
                tenant =>
                    tenant.Id == tenantId
                    && tenant.Status == TenantStatus.Active
                    && (tenant.NormalizedPhone != null || tenant.Email != null),
                token
            );
        return eligible ? Result.Success() : Result.Failure(ContractErrors.HolderNotEligible());
    }
}
