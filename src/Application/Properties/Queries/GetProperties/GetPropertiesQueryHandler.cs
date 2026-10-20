using AutoMapper;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Pagination;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Properties.Queries.GetProperties;

public sealed class GetPropertiesQueryHandler(
    IApplicationDbContext context,
    IUser currentUser,
    IPropertyScopeResolver scopeResolver,
    IMapper mapper
) : IRequestHandler<GetPropertiesQuery, Result<PagedResult<PropertySummaryDto>>>
{
    public async Task<Result<PagedResult<PropertySummaryDto>>> Handle(
        GetPropertiesQuery request,
        CancellationToken cancellationToken
    )
    {
        if (currentUser.Id is not { } userId)
        {
            return Result<PagedResult<PropertySummaryDto>>.Failure(
                ApplicationErrors.Unauthenticated()
            );
        }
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
            query = query.Where(property =>
                property.Code.NormalizedValue.Contains(normalizedSearch)
                || property.Name.ToUpper().Contains(normalizedSearch)
            );
        }

        if (!string.IsNullOrWhiteSpace(request.Status))
        {
            var status = PropertyStatusExtensions.FromCanonicalValue(request.Status);
            query = query.Where(property => property.Status == status);
        }

        return await query
            .OrderBy(property => property.Code.NormalizedValue)
            .ThenBy(property => property.Id)
            .ToPagedResultAsync<Property, PropertySummaryDto>(
                request,
                mapper.ConfigurationProvider,
                cancellationToken
            );
    }
}
