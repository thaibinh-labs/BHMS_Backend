using BHMS_Backend.Application.Common.Exceptions;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Properties.Queries.ListProperties;

[Authorize(Capabilities.PropertyRead)]
public sealed record ListPropertiesQuery(
    string? Search,
    string? Status,
    int Page = 1,
    int PageSize = 20) : IRequest<PropertyPage>;

public sealed class ListPropertiesQueryValidator : AbstractValidator<ListPropertiesQuery>
{
    public ListPropertiesQueryValidator()
    {
        RuleFor(query => query.Search).Must(value => value is null || value.Trim().Length <= 100)
            .WithMessage("Search must not exceed 100 characters.").OverridePropertyName("search");
        RuleFor(query => query.Status).Must(value => value is null
            || value is "active" or "inactive")
            .WithMessage("Status must be 'active' or 'inactive'.").OverridePropertyName("status");
        RuleFor(query => query.Page).InclusiveBetween(1, int.MaxValue / 100)
            .WithMessage("Page must be at least 1 and within the supported range.").OverridePropertyName("page");
        RuleFor(query => query.PageSize).InclusiveBetween(1, 100)
            .WithMessage("Page size must be between 1 and 100.").OverridePropertyName("pageSize");
    }
}

public sealed class ListPropertiesQueryHandler(
    IApplicationDbContext context,
    IUser currentUser,
    IPropertyScopeResolver scopeResolver)
    : IRequestHandler<ListPropertiesQuery, PropertyPage>
{
    public async Task<PropertyPage> Handle(ListPropertiesQuery request, CancellationToken cancellationToken)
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
            var search = request.Search.Trim();
            var normalizedSearch = search.ToUpperInvariant();
            var nameSearch = search.ToLowerInvariant();
            query = query.Where(property => property.Code.NormalizedValue.Contains(normalizedSearch)
                || property.Name.ToLower().Contains(nameSearch));
        }

        if (request.Status is not null)
        {
            var status = PropertyStatusExtensions.FromCanonicalValue(request.Status);
            query = query.Where(property => property.Status == status);
        }

        var totalCount = await query.CountAsync(cancellationToken);
        var offset = checked((request.Page - 1) * request.PageSize);
        var items = await query
            .OrderBy(property => property.Code.NormalizedValue)
            .ThenBy(property => property.Id)
            .Skip(offset)
            .Take(request.PageSize)
            .Select(property => new PropertyDto(
                property.Id,
                property.Code.Value,
                property.Name,
                property.Address,
                property.Description,
                property.Status.ToCanonicalValue(),
                property.Version))
            .ToListAsync(cancellationToken);

        return new PropertyPage(items, request.Page, request.PageSize, totalCount);
    }
}
