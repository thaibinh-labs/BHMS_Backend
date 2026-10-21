using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Common.Interfaces;

public interface IApplicationDbContext
{
    DbSet<Property> Properties { get; }

    DbSet<Building> Buildings { get; }

    DbSet<Floor> Floors { get; }

    DbSet<Room> Rooms { get; }

    void SetOriginalRoomVersion(Room room, uint version);

    void SetOriginalFloorVersion(Floor floor, uint version);

    void SetOriginalBuildingVersion(Building building, uint version);

    void SetOriginalPropertyVersion(Property property, uint version);

    Task<IApplicationTransaction> BeginSerializableTransactionAsync(
        CancellationToken cancellationToken = default
    );

    Task<int> SaveChangesAsync(CancellationToken cancellationToken);

    void ClearTracking();
}
