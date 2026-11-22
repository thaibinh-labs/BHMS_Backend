using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Pagination;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Domain.Contracts;
using BHMS_Backend.Domain.Tenants;

namespace BHMS_Backend.Application.Contracts.Queries.SearchContracts;

public sealed class SearchContractsQueryHandler(
    IApplicationDbContext context,
    IUser currentUser,
    IAccessService accessService
) : IRequestHandler<SearchContractsQuery, Result<PagedResult<ContractSummaryDto>>>
{
    public async Task<Result<PagedResult<ContractSummaryDto>>> Handle(
        SearchContractsQuery request,
        CancellationToken cancellationToken
    )
    {
        if (currentUser.Id is not { } userId)
        {
            return Result<PagedResult<ContractSummaryDto>>.Failure(
                ApplicationErrors.Unauthenticated()
            );
        }
        var access = await accessService.GetPropertyAccessAsync(
            userId,
            request.PropertyId,
            cancellationToken
        );
        if (access.IsFailure)
        {
            return Result<PagedResult<ContractSummaryDto>>.Failure(access.Error);
        }
        var showName = access.Value.EffectiveCapabilities.Contains(Capabilities.ContractManage);

        // Scope first, so filters, totalCount and paging only ever see this Property's Contracts.
        var contracts = context
            .Contracts.AsNoTracking()
            .Where(c => c.PropertyId == request.PropertyId);
        if (!string.IsNullOrWhiteSpace(request.Code))
        {
            var code = request.Code.Trim().ToUpperInvariant();
            contracts = contracts.Where(contract => contract.Code.Contains(code));
        }
        if (request.RoomId is { } roomId)
        {
            contracts = contracts.Where(contract => contract.RoomId == roomId);
        }
        if (request.Status is { } statusValue)
        {
            var status = ContractStatusExtensions.FromCanonicalValue(statusValue);
            contracts = contracts.Where(contract => contract.Status == status);
        }
        if (request.StartFrom is { } from)
        {
            contracts = contracts.Where(contract => contract.StartDate >= from);
        }
        if (request.StartTo is { } to)
        {
            contracts = contracts.Where(contract => contract.StartDate <= to);
        }
        var rows =
            from contract in contracts
            join room in context.Rooms.AsNoTracking() on contract.RoomId equals room.Id
            join member in context
                .ContractMembers.AsNoTracking()
                .Where(m => m.Role == ContractMemberRole.PrimaryContractHolder)
                on contract.Id equals member.ContractId
            join tenant in context.Tenants.AsNoTracking() on member.TenantId equals tenant.Id
            select new
            {
                Contract = contract,
                RoomCode = room.Code.Value,
                tenant.FullName,
                tenant.NormalizedFullName,
                tenant.Phone,
            };
        if (!string.IsNullOrWhiteSpace(request.HolderName))
        {
            var name = TenantText.NormalizeName(request.HolderName);
            rows = rows.Where(row => row.NormalizedFullName.Contains(name));
        }
        var page = await rows.OrderByDescending(row => row.Contract.CodeSequence)
            .ThenBy(row => row.Contract.Id)
            .ToPagedResultAsync(
                request,
                row => new ContractSummaryRow(
                    row.Contract.Id,
                    row.Contract.Code,
                    row.Contract.RoomId,
                    row.RoomCode,
                    row.Contract.Status,
                    row.Contract.StartDate,
                    row.Contract.PlannedEndDate,
                    row.Contract.Terms.RentAmount,
                    showName ? row.FullName : null,
                    row.Phone,
                    row.Contract.Version
                ),
                cancellationToken
            );
        return page.IsFailure
            ? Result<PagedResult<ContractSummaryDto>>.Failure(page.Error)
            : Result<PagedResult<ContractSummaryDto>>.Success(
                new PagedResult<ContractSummaryDto>(
                    page.Value.Items.Select(row => new ContractSummaryDto(
                            row.Id,
                            row.Code,
                            row.RoomId,
                            row.RoomCode,
                            row.Status.ToCanonicalValue(),
                            row.StartDate,
                            row.PlannedEndDate,
                            row.RentAmount,
                            row.HolderName,
                            row.HolderPhone,
                            row.Version
                        ))
                        .ToList(),
                    page.Value.TotalCount,
                    page.Value.Page,
                    page.Value.PageSize
                )
            );
    }

    /// <summary>The stored enum travels to memory first; EF cannot run the canonical mapping.</summary>
    private sealed record ContractSummaryRow(
        Guid Id,
        string Code,
        Guid RoomId,
        string RoomCode,
        ContractStatus Status,
        DateOnly StartDate,
        DateOnly? PlannedEndDate,
        long RentAmount,
        string? HolderName,
        string? HolderPhone,
        uint Version
    );
}
