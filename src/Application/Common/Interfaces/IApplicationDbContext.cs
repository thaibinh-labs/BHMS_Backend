using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Common.Interfaces;

public interface IApplicationDbContext
{
    DbSet<Property> Properties { get; }

    void SetOriginalPropertyVersion(Property property, uint version);

    Task<IApplicationTransaction> BeginSerializableTransactionAsync(
        CancellationToken cancellationToken = default);

    Task<int> SaveChangesAsync(CancellationToken cancellationToken);
}
