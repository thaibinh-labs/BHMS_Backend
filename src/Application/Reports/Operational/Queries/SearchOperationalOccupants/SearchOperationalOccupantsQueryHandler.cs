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
        public required Property Property { get; init; }
        public required Room Room { get; init; }
        public required Tenant Tenant { get; init; }
    }

    private sealed record Row(
        Guid Id,
        Guid PropertyId,
        string PropertyCode,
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
            scope =>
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
                    join property in context.Properties.AsNoTracking()
                        on contract.PropertyId equals property.Id
                    join room in context.Rooms.AsNoTracking() on contract.RoomId equals room.Id
                    join tenant in context.Tenants.AsNoTracking()
                        on occupancy.TenantId equals tenant.Id
                    select new Source
                    {
                        Occupancy = occupancy,
                        Contract = contract,
                        Property = property,
                        Room = room,
                        Tenant = tenant,
                    }
                )
                    .OrderBy(row => row.Property.Code.NormalizedValue)
                    .ThenBy(row => row.Room.NormalizedCode)
                    .ThenBy(row => row.Tenant.NormalizedFullName)
                    .ThenBy(row => row.Occupancy.Id);
            },
            row => new Row(
                row.Occupancy.Id,
                row.Contract.PropertyId,
                row.Property.Code.Value,
                row.Tenant.Id,
                row.Tenant.FullName,
                row.Tenant.Phone,
                row.Room.Id,
                row.Room.Code.Value,
                row.Contract.Id,
                row.Contract.Code,
                row.Occupancy.StartDate
            ),
            row =>
            {
                var visible = canSeeTenant(row.PropertyId);
                return new OperationalOccupantRowDto(
                    row.Id,
                    row.PropertyId,
                    row.PropertyCode,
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
