using BHMS_Backend.Application.Common.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BHMS_Backend.Infrastructure.Data;

internal sealed class PropertyVersionReader(IServiceScopeFactory scopeFactory)
    : IPropertyVersionReader
{
    public async Task<uint?> GetCurrentVersionAsync(Guid propertyId, CancellationToken cancellationToken = default)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        return await context.Properties.AsNoTracking()
            .Where(property => property.Id == propertyId)
            .Select(property => (uint?)property.Version)
            .SingleOrDefaultAsync(cancellationToken);
    }
}
