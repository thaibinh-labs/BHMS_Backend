using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Properties.Queries.GetProperties;

public sealed class GetPropertiesQueryHandler(
    IApplicationDbContext context,
    IUser currentUser,
    IPropertyScopeResolver scopeResolver)
    : IRequestHandler<GetPropertiesQuery, PropertyPage>
{
    public async Task<PropertyPage> Handle(
        GetPropertiesQuery request,
        CancellationToken cancellationToken)
    {
        var userId = currentUser.Id ?? throw new UnauthorizedAccessException();
        var scope = await scopeResolver.ResolveAsync(userId, cancellationToken);
        var query = context.Properties.AsNoTracking();
        if (!scope.HasGlobalAccess)
        {
            var propertyIds = scope.PropertyIds.ToArray();
            query = query.Where(property => propertyIds.Contains(property.Id));
        }

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var normalizedSearch = request.Search.Trim().ToUpperInvariant();
            query = query.Where(property => property.Code.NormalizedValue.Contains(normalizedSearch)
                || property.Name.ToUpper().Contains(normalizedSearch));
        }

        if (!string.IsNullOrWhiteSpace(request.Status))
        {
            var status = PropertyStatusExtensions.FromCanonicalValue(request.Status);
            query = query.Where(property => property.Status == status);
        }

        var totalCount = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderBy(property => property.Code.NormalizedValue)
            .ThenBy(property => property.Id)
            .Skip((request.Page - 1) * request.PageSize)
            .Take(request.PageSize)
            .Select(property => new PropertyListItem(
                property.Id,
                property.Code.Value,
                property.Name,
                property.Address,
                property.Description,
                property.Status.ToCanonicalValue(),
                property.Version))
            .ToListAsync(cancellationToken);

        return new PropertyPage(items, totalCount, request.Page, request.PageSize);
    }
}
