using System.Text.Json;
using BHMS_Backend.Application.Common.Exceptions;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Domain.Properties;
using Microsoft.EntityFrameworkCore;

namespace BHMS_Backend.Application.Properties;

public sealed record ListRoomsQuery(
    string? Search = null,
    Guid? PropertyId = null,
    Guid? BuildingId = null,
    Guid? FloorId = null,
    string? TypeLabel = null,
    string? Status = null,
    bool AvailableOnly = false,
    int Page = 1,
    int PageSize = 20) : IRequest<RoomPage>;

public sealed record GetRoomQuery(Guid Id) : IRequest<RoomDetailDto>;

public sealed record RoomListItemDto(
    Guid Id,
    Guid PropertyId,
    string PropertyCode,
    string PropertyName,
    Guid? BuildingId,
    string? BuildingCode,
    Guid? FloorId,
    string? FloorCode,
    string Code,
    string TypeLabel,
    decimal? Area,
    long CurrentRentAmount,
    string Currency,
    int Capacity,
    int? CurrentOccupantCount,
    string Status,
    bool IsAvailable,
    uint Version);

public sealed record RoomDetailDto(RoomListItemDto Room, JsonElement? Occupants,
    JsonElement? ContractHistory, JsonElement? Meters);

public sealed record RoomPage(IReadOnlyList<RoomListItemDto> Items, int Page, int PageSize, int TotalCount);

[Authorize(Capabilities.PropertyRead)]
public sealed class ListRoomsQueryValidator : AbstractValidator<ListRoomsQuery>
{
    public ListRoomsQueryValidator()
    {
        RuleFor(x => x.Search)
            .Must(x => x is null || x.Trim().Length <= 100)
            .WithMessage("Search must not exceed 100 characters.")
            .OverridePropertyName("search");
        RuleFor(x => x.TypeLabel).Must(x => x is null || (x.Trim().Length is > 0 and <= Room.TypeLabelMaxLength))
            .WithMessage($"Type label filter must contain 1 to {Room.TypeLabelMaxLength} characters.")
            .OverridePropertyName("typeLabel");
        RuleFor(x => x.Status).Must(x => x is null || x is "available" or "pending_move_in" or "occupied" or "inactive")
            .WithMessage("Status is invalid.").OverridePropertyName("status");
        RuleFor(x => x.Page)
            .InclusiveBetween(1, int.MaxValue / 100)
            .WithMessage("Page is outside the supported range.")
            .OverridePropertyName("page");
        RuleFor(x => x.PageSize)
            .InclusiveBetween(1, 100)
            .WithMessage("Page size must be between 1 and 100.")
            .OverridePropertyName("pageSize");
        RuleFor(x => x.PropertyId).Must(x => !x.HasValue || x.Value != Guid.Empty).OverridePropertyName("propertyId");
        RuleFor(x => x.BuildingId).Must(x => !x.HasValue || x.Value != Guid.Empty).OverridePropertyName("buildingId");
        RuleFor(x => x.FloorId).Must(x => !x.HasValue || x.Value != Guid.Empty).OverridePropertyName("floorId");
    }
}

[Authorize(Capabilities.PropertyRead)]
public sealed class GetRoomQueryValidator : AbstractValidator<GetRoomQuery>
{
    public GetRoomQueryValidator() => RuleFor(x => x.Id).NotEmpty();
}

public sealed class ListRoomsQueryHandler(IApplicationDbContext db, IUser user,
    IPropertyScopeResolver scopeResolver) : IRequestHandler<ListRoomsQuery, RoomPage>
{
    public async Task<RoomPage> Handle(ListRoomsQuery request, CancellationToken cancellationToken)
    {
        var userId = user.Id ?? throw new UnauthorizedAccessException();
        var scope = await scopeResolver.ResolveAsync(userId, cancellationToken);
        var propertyIds = scope.PropertyIds.ToArray();
        var query = from room in db.Rooms.AsNoTracking()
                    join property in db.Properties.AsNoTracking() on room.PropertyId equals property.Id
                    from building in db.Buildings.AsNoTracking()
                        .Where(building => building.Id == room.BuildingId
                            && building.PropertyId == room.PropertyId)
                        .DefaultIfEmpty()
                    from floor in db.Floors.AsNoTracking()
                        .Where(floor => floor.Id == room.FloorId
                            && floor.BuildingId == room.BuildingId
                            && floor.PropertyId == room.PropertyId)
                        .DefaultIfEmpty()
                    select new
                    {
                        room,
                        property,
                        building,
                        floor
                    };

        if (!scope.HasGlobalAccess)
            query = query.Where(x => propertyIds.Contains(x.room.PropertyId));
        if (request.PropertyId is Guid pid)
            query = query.Where(x => x.room.PropertyId == pid);
        if (request.BuildingId is Guid bid)
            query = query.Where(x => x.room.BuildingId == bid);
        if (request.FloorId is Guid fid)
            query = query.Where(x => x.room.FloorId == fid);
        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var search = request.Search.Trim().ToUpperInvariant();
            query = query.Where(x => EF.Property<string>(x.room, "NormalizedCode").Contains(search)
                || x.property.Code.NormalizedValue.Contains(search));
        }
        if (!string.IsNullOrWhiteSpace(request.TypeLabel))
        {
            var type = request.TypeLabel.Trim().ToUpperInvariant();
            query = query.Where(x => EF.Property<string>(x.room, "NormalizedTypeLabel") == type);
        }
        if (request.Status is not null)
        {
            var status = RoomStatusExtensions.FromCanonicalValue(request.Status);
            query = query.Where(x => x.room.Status == status);
        }
        if (request.AvailableOnly)
            query = query.Where(x => x.room.Status == RoomStatus.Available);

        var totalCount = await query.CountAsync(cancellationToken);
        var offset = checked((request.Page - 1) * request.PageSize);
        var items = await query.OrderBy(x => x.property.Code.NormalizedValue)
            .ThenBy(x => EF.Property<string>(x.room, "NormalizedCode"))
            .ThenBy(x => x.room.Id).Skip(offset).Take(request.PageSize)
            .Select(x => Project(x.room, x.property, x.building, x.floor))
            .ToListAsync(cancellationToken);
        return new RoomPage(items, request.Page, request.PageSize, totalCount);
    }

    internal static RoomListItemDto Project(Room room, Property property, Building? building, Floor? floor) =>
        new(room.Id, room.PropertyId, property.Code.Value, property.Name, room.BuildingId,
            building == null ? null : building.Code.Value, room.FloorId, floor == null ? null : floor.Code.Value,
            room.Code.Value, room.TypeLabel, room.Area, room.CurrentRent.Amount, room.CurrentRent.Currency,
            room.Capacity, null, room.Status.ToCanonicalValue(), room.Status == RoomStatus.Available, room.Version);
}

public sealed class GetRoomQueryHandler(IApplicationDbContext db, IUser user,
    IPropertyScopeResolver scopeResolver) : IRequestHandler<GetRoomQuery, RoomDetailDto>
{
    public async Task<RoomDetailDto> Handle(GetRoomQuery request, CancellationToken cancellationToken)
    {
        var userId = user.Id ?? throw new UnauthorizedAccessException();
        var scope = await scopeResolver.ResolveAsync(userId, cancellationToken);
        var propertyIds = scope.PropertyIds.ToArray();
        var query = from room in db.Rooms.AsNoTracking().Where(x => x.Id == request.Id)
                    join property in db.Properties.AsNoTracking() on room.PropertyId equals property.Id
                    from building in db.Buildings.AsNoTracking()
                        .Where(building => building.Id == room.BuildingId
                            && building.PropertyId == room.PropertyId)
                        .DefaultIfEmpty()
                    from floor in db.Floors.AsNoTracking()
                        .Where(floor => floor.Id == room.FloorId
                            && floor.BuildingId == room.BuildingId
                            && floor.PropertyId == room.PropertyId)
                        .DefaultIfEmpty()
                    select new
                    {
                        room,
                        property,
                        building,
                        floor
                    };
        if (!scope.HasGlobalAccess)
            query = query.Where(x => propertyIds.Contains(x.room.PropertyId));
        var row = await query.SingleOrDefaultAsync(cancellationToken)
            ?? throw new NotFoundException("Room", request.Id.ToString("D"));
        return new RoomDetailDto(ListRoomsQueryHandler.Project(row.room, row.property, row.building, row.floor),
            null, null, null);
    }
}

