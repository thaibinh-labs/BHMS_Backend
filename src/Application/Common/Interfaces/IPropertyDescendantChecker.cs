namespace BHMS_Backend.Application.Common.Interfaces;

public interface IPropertyDescendantChecker
{
    Task<bool> HasActiveDescendantsAsync(Guid propertyId, CancellationToken cancellationToken = default);
}
