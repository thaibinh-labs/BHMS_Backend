using BHMS_Backend.Domain.Contracts;
using BHMS_Backend.Domain.Occupancies;
using BHMS_Backend.Domain.Properties;
using BHMS_Backend.Domain.Tenants;

namespace BHMS_Backend.Application.Common.Interfaces;

public interface IApplicationDbContext
{
    DbSet<Property> Properties { get; }

    DbSet<Building> Buildings { get; }

    DbSet<Floor> Floors { get; }

    DbSet<Room> Rooms { get; }

    DbSet<Tenant> Tenants { get; }

    DbSet<TenantPropertyLink> TenantPropertyLinks { get; }

    DbSet<TenantAttachment> TenantAttachments { get; }

    DbSet<Contract> Contracts { get; }

    DbSet<ContractMember> ContractMembers { get; }

    DbSet<ContractDeposit> ContractDeposits { get; }

    DbSet<ContractAttachment> ContractAttachments { get; }

    DbSet<Occupancy> Occupancies { get; }

    void SetOriginalRoomVersion(Room room, uint version);

    void SetOriginalTenantVersion(Tenant tenant, uint version);

    void SetOriginalContractVersion(Contract contract, uint version);

    void SetOriginalFloorVersion(Floor floor, uint version);

    void SetOriginalBuildingVersion(Building building, uint version);

    void SetOriginalPropertyVersion(Property property, uint version);

    /// <summary>
    /// Hands out the next Contract sequence of a Property. The counter row stays locked until the
    /// transaction ends, so two creators never share a number.
    /// </summary>
    Task<int> NextContractSequenceAsync(Guid propertyId, CancellationToken cancellationToken);

    Task<IApplicationTransaction> BeginSerializableTransactionAsync(
        CancellationToken cancellationToken = default
    );

    Task<int> SaveChangesAsync(CancellationToken cancellationToken);

    void ClearTracking();
}
