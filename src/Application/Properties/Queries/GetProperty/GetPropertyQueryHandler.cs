using AutoMapper;
using AutoMapper.QueryableExtensions;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Properties.Queries.GetProperty;

public sealed class GetPropertyQueryHandler(
    IApplicationDbContext context,
    IUser currentUser,
    IPropertyScopeResolver scopeResolver,
    IMapper mapper
) : IRequestHandler<GetPropertyQuery, Result<PropertyDto>>
{
    public async Task<Result<PropertyDto>> Handle(
        GetPropertyQuery request,
        CancellationToken cancellationToken
    )
    {
        if (currentUser.Id is not { } userId)
        {
            return Result<PropertyDto>.Failure(ApplicationErrors.Unauthenticated());
        }
        var scope = await scopeResolver.ResolveAsync(userId, cancellationToken);
        var propertyIds = scope.PropertyIds.ToArray();
        var property = await context
            .Properties.AsNoTracking()
            .Where(candidate =>
                candidate.Id == request.PropertyId
                && (scope.HasGlobalAccess || propertyIds.Contains(candidate.Id))
            )
            .ProjectTo<PropertyDto>(mapper.ConfigurationProvider)
            .SingleOrDefaultAsync(cancellationToken);

        return property is null
            ? Result<PropertyDto>.Failure(
                ApplicationErrors.NotFound(ResourceNames.Property, request.PropertyId)
            )
            : Result<PropertyDto>.Success(property);
    }
}
