using BHMS_Backend.Application.Common.Exceptions;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Security;
using Microsoft.EntityFrameworkCore;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Properties.Queries.GetProperty;

[Authorize(Capabilities.PropertyRead)]
public sealed record GetPropertyQuery(Guid Id) : IRequest<PropertyDto>;

public sealed class GetPropertyQueryHandler(
    IApplicationDbContext context,
    IUser currentUser,
    IPropertyScopeResolver scopeResolver)
    : IRequestHandler<GetPropertyQuery, PropertyDto>
{
    public async Task<PropertyDto> Handle(GetPropertyQuery request, CancellationToken cancellationToken)
    {
        var userId = currentUser.Id ?? throw new UnauthorizedAccessException();
        var scope = await scopeResolver.ResolveAsync(userId, cancellationToken);
        var query = context.Properties.AsNoTracking().Where(property => property.Id == request.Id);
        if (!scope.HasGlobalAccess)
        {
            var propertyIds = scope.PropertyIds.ToArray();
            query = query.Where(property => propertyIds.Contains(property.Id));
        }

        return await query.Select(property => new PropertyDto(
                property.Id,
                property.Code.Value,
                property.Name,
                property.Address,
                property.Description,
                property.Status.ToCanonicalValue(),
                property.Version))
            .SingleOrDefaultAsync(cancellationToken)
            ?? throw new NotFoundException("Property", request.Id.ToString("D"));
    }
}
