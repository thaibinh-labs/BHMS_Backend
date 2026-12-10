using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Properties.Rooms.Queries;
using BHMS_Backend.Application.Reports.Common;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Reports.Operational.Queries.SearchOperationalRooms;

public sealed class SearchOperationalRoomsQueryHandler(
    IApplicationDbContext context,
    ICurrentAccess access,
    TimeProvider timeProvider
) : IRequestHandler<SearchOperationalRoomsQuery, Result<ReportPage<OperationalRoomRowDto>>>
{
    public Task<Result<ReportPage<OperationalRoomRowDto>>> Handle(
        SearchOperationalRoomsQuery request,
        CancellationToken cancellationToken
    ) =>
        ReportPaging.ReadAsync(
            context,
            timeProvider,
            access,
            request,
            scope =>
            {
                var rows = RoomReadQuery.InScope(context, scope);
                if (request.BuildingId is { } buildingId)
                {
                    rows = rows.Where(row => row.Room.BuildingId == buildingId);
                }
                if (request.FloorId is { } floorId)
                {
                    rows = rows.Where(row => row.Room.FloorId == floorId);
                }
                if (!string.IsNullOrWhiteSpace(request.TypeLabel))
                {
                    var label = request.TypeLabel.Trim();
                    rows = rows.Where(row => row.Room.TypeLabel == label);
                }
                if (!string.IsNullOrEmpty(request.Status))
                {
                    var status = RoomStatusExtensions.FromCanonicalValue(request.Status);
                    rows = rows.Where(row => row.Room.Status == status);
                }
                return rows.OrderBy(row => row.Property.Code.NormalizedValue)
                    .ThenBy(row => row.Room.NormalizedCode)
                    .ThenBy(row => row.Room.Id);
            },
            row => new OperationalRoomRowDto(
                row.Room.Id,
                row.Room.PropertyId,
                row.Property.Code.Value,
                row.Property.Name,
                row.Room.Code.Value,
                row.Building == null ? null : row.Building.Code.Value,
                row.Building == null ? null : row.Building.Name,
                row.Floor == null ? null : row.Floor.Code.Value,
                row.Floor == null ? null : row.Floor.Name,
                row.Room.TypeLabel,
                row.Room.Capacity,
                row.Room.Status.ToCanonicalValue(),
                row.CurrentOccupantCount
            ),
            row => row,
            cancellationToken
        );
}
