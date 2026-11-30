using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Domain.Contracts;

namespace BHMS_Backend.Application.Tenants.Queries.GetTenantContractRoles;

public sealed class GetTenantContractRolesQueryHandler(IApplicationDbContext context)
    : IRequestHandler<GetTenantContractRolesQuery, Result<IReadOnlyList<TenantContractRoleDto>>>
{
    public async Task<Result<IReadOnlyList<TenantContractRoleDto>>> Handle(
        GetTenantContractRolesQuery request,
        CancellationToken cancellationToken
    )
    {
        // Missing and not-readable Tenants share one 404, as the profile does.
        var readable = await context
            .Tenants.AsNoTracking()
            .Where(TenantQueries.ActiveAt(request.PropertyId))
            .AnyAsync(tenant => tenant.Id == request.TenantId, cancellationToken);
        if (!readable)
        {
            return Result<IReadOnlyList<TenantContractRoleDto>>.Failure(
                ApplicationErrors.NotFound(ResourceNames.Tenant, request.TenantId)
            );
        }
        // Only Contracts of the route Property: another Property's Contracts are not its business.
        var rows = await (
            from member in context.ContractMembers.AsNoTracking()
            where member.TenantId == request.TenantId
            join contract in context.Contracts.AsNoTracking()
                on member.ContractId equals contract.Id
            where contract.PropertyId == request.PropertyId
            join room in context.Rooms.AsNoTracking() on contract.RoomId equals room.Id
            orderby contract.StartDate descending, contract.CodeSequence descending
            select new TenantContractRoleDto(
                contract.Id,
                contract.Code,
                contract.Status.ToCanonicalValue(),
                member.Role,
                member.Role == ContractMemberRole.PrimaryContractHolder,
                room.Id,
                room.Code.Value,
                contract.StartDate,
                contract.PlannedEndDate,
                contract.ActualEndDate
            )
        ).ToListAsync(cancellationToken);
        return Result<IReadOnlyList<TenantContractRoleDto>>.Success(rows);
    }
}
