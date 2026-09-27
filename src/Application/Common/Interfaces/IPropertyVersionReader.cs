namespace BHMS_Backend.Application.Common.Interfaces;

public interface IPropertyVersionReader
{
    Task<uint?> GetCurrentVersionAsync(Guid propertyId, CancellationToken cancellationToken = default);
}
