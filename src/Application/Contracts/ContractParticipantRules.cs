using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Domain.Occupancies;
using BHMS_Backend.Domain.Tenants;

namespace BHMS_Backend.Application.Contracts;

/// <summary>
/// What a Contract needs from its participants, checked when they are saved and again at
/// activation: who may take part, and whether their stays collide with others.
/// </summary>
internal static class ContractParticipantRules
{
    /// <summary>One Occupant and the day the stay would start.</summary>
    internal readonly record struct Stay(Guid TenantId, DateOnly Start);

    /// <summary>
    /// Members and Occupants are active Tenants linked at the Property, and the primary holder can
    /// be reached (BR-OCC-004). A missing, inactive, unlinked or elsewhere Tenant is one answer.
    /// </summary>
    internal static async Task<Result> CheckEligibilityAsync(
        IApplicationDbContext context,
        Guid propertyId,
        Guid primaryHolderId,
        IReadOnlyCollection<Guid> coTenantIds,
        IReadOnlyCollection<Guid> occupantIds,
        CancellationToken token
    )
    {
        var ids = coTenantIds.Concat(occupantIds).Append(primaryHolderId).Distinct().ToList();
        var eligible = await context
            .Tenants.AsNoTracking()
            .Where(tenant =>
                ids.Contains(tenant.Id)
                && tenant.Status == TenantStatus.Active
                && context.TenantPropertyLinks.Any(link =>
                    link.TenantId == tenant.Id
                    && link.PropertyId == propertyId
                    && link.EndedAt == null
                )
            )
            .Select(tenant => new
            {
                tenant.Id,
                HasContact = tenant.NormalizedPhone != null || tenant.Email != null,
            })
            .ToDictionaryAsync(tenant => tenant.Id, token);
        if (!eligible.TryGetValue(primaryHolderId, out var holder) || !holder.HasContact)
        {
            return Result.Failure(ContractErrors.HolderNotEligible());
        }
        if (coTenantIds.Any(id => !eligible.ContainsKey(id)))
        {
            return Result.Failure(ContractErrors.ParticipantNotEligible(ContractFields.CoTenants));
        }
        return occupantIds.Any(id => !eligible.ContainsKey(id))
            ? Result.Failure(ContractErrors.ParticipantNotEligible(ContractFields.Occupants))
            : Result.Success();
    }

    /// <summary>
    /// A stay may not overlap another stay of the same Tenant under any other Contract that is not
    /// cancelled (BR-OCC-012). Names the Contract only when it is at the same Property.
    /// </summary>
    internal static async Task<Result> CheckOverlapAsync(
        IApplicationDbContext context,
        Guid propertyId,
        Guid contractId,
        IReadOnlyCollection<Stay> stays,
        CancellationToken token
    )
    {
        var tenantIds = stays.Select(stay => stay.TenantId).ToList();
        var others = await context
            .Occupancies.AsNoTracking()
            .Where(occupancy =>
                tenantIds.Contains(occupancy.TenantId)
                && occupancy.ContractId != contractId
                && occupancy.Status != OccupancyStatus.Cancelled
            )
            .ToListAsync(token);
        foreach (var stay in stays)
        {
            var conflict = others.FirstOrDefault(other =>
                other.TenantId == stay.TenantId && other.OverlapsWith(stay.Start, null)
            );
            if (conflict is null)
            {
                continue;
            }
            var code = await context
                .Contracts.AsNoTracking()
                .Where(candidate =>
                    candidate.Id == conflict.ContractId && candidate.PropertyId == propertyId
                )
                .Select(candidate => candidate.Code)
                .SingleOrDefaultAsync(token);
            return Result.Failure(ContractErrors.StayOverlap(code));
        }
        return Result.Success();
    }
}
