using BHMS_Backend.Application.Common.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace BHMS_Backend.Infrastructure.Data;

/// <summary>
/// Checks persisted hierarchy rows before a Property lifecycle transition.
/// </summary>
internal sealed class PropertyDescendantChecker(ApplicationDbContext context) : IPropertyDescendantChecker
{
    public async Task<bool> HasActiveDescendantsAsync(Guid propertyId, CancellationToken cancellationToken = default) =>
        await context.Buildings.AnyAsync(x => x.PropertyId == propertyId && x.Status == Domain.Properties.PropertyStatus.Active, cancellationToken)
        || await context.Floors.AnyAsync(x => x.PropertyId == propertyId && x.Status == Domain.Properties.PropertyStatus.Active, cancellationToken)
        || await context.Rooms.AnyAsync(x => x.PropertyId == propertyId && x.Status != Domain.Properties.RoomStatus.Inactive, cancellationToken);
}
