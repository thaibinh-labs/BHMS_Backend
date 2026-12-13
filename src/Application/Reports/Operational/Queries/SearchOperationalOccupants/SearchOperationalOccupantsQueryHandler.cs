using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Reports.Common;
using BHMS_Backend.Domain.Contracts;
using BHMS_Backend.Domain.Occupancies;
using BHMS_Backend.Domain.Properties;
using BHMS_Backend.Domain.Tenants;

namespace BHMS_Backend.Application.Reports.Operational.Queries.SearchOperationalOccupants;

public sealed class SearchOperationalOccupantsQueryHandler(
    IApplicationDbContext context,
    ICurrentAccess access,
    TimeProvider timeProvider
) : IRequestHandler<SearchOperationalOccupantsQuery, Result<ReportPage<OperationalOccupantRowDto>>>
{
    private sealed class Source
    {
        public required Occupancy Occupancy { get; init; }
        public required Contract Contract { get; init; }
        public required Room Room { get; init; }
        public required Tenant Tenant { get; init; }
    }

    private sealed record Row(
        Guid Id,
        Guid PropertyId,
        Guid TenantId,
        string TenantName,
        string? TenantPhone,
        Guid RoomId,
        string RoomCode,
        Guid ContractId,
        string ContractCode,
        DateOnly StartDate
    );

    public Task<Result<ReportPage<OperationalOccupantRowDto>>> Handle(
        SearchOperationalOccupantsQuery request,
        CancellationToken cancellationToken
    )
    {
        var canSeeTenant = ReportVisibility.Holds(access.Scope, Capabilities.TenantRead);
        return ReportPaging.ReadAsync(
            context,
            timeProvider,
            access,
            request,
            (scope, frame) =>
            {
                var contracts = scope.Apply(
                    context.Contracts.AsNoTracking(),
                    contract => contract.PropertyId
                );
                if (request.RoomId is { } roomId)
                {
                    contracts = contracts.Where(contract => contract.RoomId == roomId);
                }
                return (
                    from occupancy in context.Occupancies.AsNoTracking()
                    where occupancy.Status == OccupancyStatus.Active
                    join contract in contracts on occupancy.ContractId equals contract.Id
                    join room in context.Rooms.AsNoTracking() on contract.RoomId equals room.Id
                    join tenant in context.Tenants.AsNoTracking()
                        on occupancy.TenantId equals tenant.Id
                    select new Source
                    {
                        Occupancy = occupancy,
                        Contract = contract,
                        Room = room,
                        Tenant = tenant,
                    }
                )
                    .OrderBy(row => Array.IndexOf(frame.Order, row.Contract.PropertyId))
                    .ThenBy(row => row.Room.NormalizedCode)
                    .ThenBy(row => row.Tenant.NormalizedFullName)
                    .ThenBy(row => row.Occupancy.Id);
            },
            row => new Row(
                row.Occupancy.Id,
                row.Contract.PropertyId,
                row.Tenant.Id,
                row.Tenant.FullName,
                row.Tenant.Phone,
                row.Room.Id,
                row.Room.Code.Value,
                row.Contract.Id,
                row.Contract.Code,
                row.Occupancy.StartDate
            ),
            (row, frame) =>
            {
                var visible = canSeeTenant(row.PropertyId);
                return new OperationalOccupantRowDto(
                    row.Id,
                    row.PropertyId,
                    frame.Property(row.PropertyId).Code,
                    frame.Property(row.PropertyId).Name,
                    row.TenantId,
                    visible ? row.TenantName : null,
                    visible ? row.TenantPhone : null,
                    row.RoomId,
                    row.RoomCode,
                    row.ContractId,
                    row.ContractCode,
                    row.StartDate
                );
            },
            cancellationToken
        );
    }
}
