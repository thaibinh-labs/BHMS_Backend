using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Reports.Common;
using BHMS_Backend.Domain.Common;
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
        public required Property Property { get; init; }
        public required Room Room { get; init; }
        public Tenant? Tenant { get; init; }
    }

    private sealed record Row(
        Guid Id,
        Guid PropertyId,
        string PropertyCode,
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
        var today = BusinessCalendar.Today(timeProvider.GetUtcNow());
        var lastEnding = OperationalRules.LastEndingSoonDate(today);
        var canSeeHolder = ReportVisibility.Holds(access.Scope, Capabilities.ContractManage);
        return ReportPaging.ReadAsync(
            context,
            timeProvider,
            access,
            request,
            scope =>
            {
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
                    join property in context.Properties.AsNoTracking()
                        on contract.PropertyId equals property.Id
                    join room in context.Rooms.AsNoTracking() on contract.RoomId equals room.Id
                    join member in context
                        .ContractMembers.AsNoTracking()
                        .Where(member => member.Role == ContractMemberRole.PrimaryContractHolder)
                        on contract.Id equals member.ContractId
                        into members
                    from member in members.DefaultIfEmpty()
                    join tenant in context.Tenants.AsNoTracking()
                        on member.TenantId equals tenant.Id
                        into tenants
                    from tenant in tenants.DefaultIfEmpty()
                    select new Source
                    {
                        Contract = contract,
                        Property = property,
                        Room = room,
                        Tenant = tenant,
                    }
                )
                    .OrderBy(row => row.Property.Code.NormalizedValue)
                    .ThenBy(row => row.Property.Id)
                    .ThenBy(row => row.Contract.PlannedEndDate == null)
                    .ThenBy(row => row.Contract.PlannedEndDate)
                    .ThenBy(row => row.Contract.Code)
                    .ThenBy(row => row.Contract.Id);
            },
            row => new Row(
                row.Contract.Id,
                row.Contract.PropertyId,
                row.Property.Code.Value,
                row.Contract.Code,
                row.Contract.RoomId,
                row.Room.Code.Value,
                row.Tenant == null ? null : row.Tenant.FullName,
                row.Contract.StartDate,
                row.Contract.PlannedEndDate
            ),
            row => new OperationalContractRowDto(
                row.Id,
                row.PropertyId,
                row.PropertyCode,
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
