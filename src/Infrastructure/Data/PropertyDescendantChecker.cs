using BHMS_Backend.Application.Common.Interfaces;

namespace BHMS_Backend.Infrastructure.Data;

/// <summary>
/// Checkpoint 2.4 has no persisted Building, Floor, or Room entities yet, so a Property cannot
/// currently have a descendant row. The hierarchy checkpoint extends this checker with those tables.
/// </summary>
internal sealed class PropertyDescendantChecker : IPropertyDescendantChecker
{
    public Task<bool> HasActiveDescendantsAsync(Guid propertyId, CancellationToken cancellationToken = default) =>
        Task.FromResult(false);
}
