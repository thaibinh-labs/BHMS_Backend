using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Reports.Common;
using BHMS_Backend.Domain.Contracts;
using BHMS_Backend.Domain.Properties;
using BHMS_Backend.Domain.Tenants;

namespace BHMS_Backend.Application.Reports.Operational.Queries.SearchOperationalContracts;

public sealed class SearchOperationalContractsQueryHandler(
    IApplicationDbContext context,
    ICurrentAccess access,
    TimeProvider timeProvider
) : IRequestHandler<SearchOperationalContractsQuery, Result<ReportPage<OperationalContractRowDto>>>
{
    private sealed class Source
    {
        public required Contract Contract { get; init; }
        public required Room Room { get; init; }
    }

    private sealed record Row(
        Guid Id,
        Guid PropertyId,
        string Code,
        Guid RoomId,
        string RoomCode,
        string? HolderName,
        DateOnly StartDate,
        DateOnly? PlannedEndDate
    );

    public Task<Result<ReportPage<OperationalContractRowDto>>> Handle(
        SearchOperationalContractsQuery request,
        CancellationToken cancellationToken
    )
    {
        var canSeeHolder = ReportVisibility.Holds(access.Scope, Capabilities.ContractManage);
        return ReportPaging.ReadAsync(
            context,
            timeProvider,
            access,
            request,
            (scope, frame) =>
            {
                var today = frame.Today;
                var lastEnding = OperationalRules.LastEndingSoonDate(today);
                var contracts = scope
                    .Apply(context.Contracts.AsNoTracking(), contract => contract.PropertyId)
                    .Where(contract => contract.Status == ContractStatus.Active);
                if (request.RoomId is { } roomId)
                {
                    contracts = contracts.Where(contract => contract.RoomId == roomId);
                }
                if (request.StartFrom is { } from)
                {
                    contracts = contracts.Where(contract => contract.StartDate >= from);
                }
                if (request.StartTo is { } to)
                {
                    contracts = contracts.Where(contract => contract.StartDate <= to);
                }
                if (request.EndingSoon == true)
                {
                    contracts = contracts.Where(contract =>
                        contract.PlannedEndDate >= today && contract.PlannedEndDate <= lastEnding
                    );
                }
                return (
                    from contract in contracts
                    join room in context.Rooms.AsNoTracking() on contract.RoomId equals room.Id
                    select new Source { Contract = contract, Room = room }
                )
                    .OrderBy(row => Array.IndexOf(frame.Order, row.Contract.PropertyId))
                    .ThenBy(row => row.Contract.PlannedEndDate == null)
                    .ThenBy(row => row.Contract.PlannedEndDate)
                    .ThenBy(row => row.Contract.Code)
                    .ThenBy(row => row.Contract.Id);
            },
            // The holder is looked up for the rows of the page only, so the count never joins it.
            row => new Row(
                row.Contract.Id,
                row.Contract.PropertyId,
                row.Contract.Code,
                row.Contract.RoomId,
                row.Room.Code.Value,
                (
                    from member in context.ContractMembers
                    where
                        member.ContractId == row.Contract.Id
                        && member.Role == ContractMemberRole.PrimaryContractHolder
                    join tenant in context.Tenants on member.TenantId equals tenant.Id
                    select tenant.FullName
                ).FirstOrDefault(),
                row.Contract.StartDate,
                row.Contract.PlannedEndDate
            ),
            (row, frame) =>
                new OperationalContractRowDto(
                    row.Id,
                    row.PropertyId,
                    frame.Property(row.PropertyId).Code,
                    frame.Property(row.PropertyId).Name,
                    row.Code,
                    row.RoomId,
                    row.RoomCode,
                    canSeeHolder(row.PropertyId) ? row.HolderName : null,
                    row.StartDate,
                    row.PlannedEndDate,
                    ContractStatus.Active.ToCanonicalValue()
                ),
            cancellationToken
        );
    }
}
