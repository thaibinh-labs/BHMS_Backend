using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Domain.Contracts;
using BHMS_Backend.Domain.Occupancies;

namespace BHMS_Backend.Application.Tenants;

/// <summary>What a Tenant may not do while it still has a role in a Contract, wherever that Contract is.</summary>
internal static class TenantContractGuards
{
    /// <summary>
    /// A member of an active Contract, or a Tenant with a current stay, cannot be deactivated.
    /// Draft and pending Contracts do not block: they reserve nothing.
    /// </summary>
    internal static async Task<bool> HasActiveRoleAsync(
        IApplicationDbContext context,
        Guid tenantId,
        CancellationToken token
    )
    {
        var inActiveContract = await context.Contracts.AnyAsync(
            contract =>
                contract.Status == ContractStatus.Active
                && (
                    contract.Members.Any(member => member.TenantId == tenantId)
                    || contract.Occupancies.Any(occupancy => occupancy.TenantId == tenantId)
                ),
            token
        );
        return inActiveContract
            || await context.Occupancies.AnyAsync(
                occupancy =>
                    occupancy.TenantId == tenantId && occupancy.Status == OccupancyStatus.Active,
                token
            );
    }

    /// <summary>
    /// The primary holder of an unfinished or running Contract keeps a phone or an email, so the
    /// Contract keeps its main contact.
    /// </summary>
    internal static Task<bool> IsPrimaryHolderOfOpenContractAsync(
        IApplicationDbContext context,
        Guid tenantId,
        CancellationToken token
    ) =>
        context.Contracts.AnyAsync(
            contract =>
                (
                    contract.Status == ContractStatus.Draft
                    || contract.Status == ContractStatus.PendingSignature
                    || contract.Status == ContractStatus.Active
                )
                && contract.Members.Any(member =>
                    member.TenantId == tenantId
                    && member.Role == ContractMemberRole.PrimaryContractHolder
                ),
            token
        );
}
