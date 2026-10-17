using AutoMapper;
using AutoMapper.QueryableExtensions;
using BHMS_Backend.Application.Common.Exceptions;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Properties.Commands.CreateProperty;

namespace BHMS_Backend.Application.Properties.Queries.GetProperty;

public sealed class GetPropertyQueryHandler(
    IApplicationDbContext context,
    IUser currentUser,
    IPropertyScopeResolver scopeResolver,
    IMapper mapper)
    : IRequestHandler<GetPropertyQuery, CreatePropertyResult>
{
    public async Task<CreatePropertyResult> Handle(
        GetPropertyQuery request,
        CancellationToken cancellationToken)
    {
        var userId = currentUser.Id ?? throw new UnauthorizedAccessException();
        var scope = await scopeResolver.ResolveAsync(userId, cancellationToken);
        var propertyIds = scope.PropertyIds.ToArray();
        var property = await context.Properties.AsNoTracking()
            .Where(candidate => candidate.Id == request.PropertyId
                && (scope.HasGlobalAccess || propertyIds.Contains(candidate.Id)))
            .ProjectTo<CreatePropertyResult>(mapper.ConfigurationProvider)
            .SingleOrDefaultAsync(cancellationToken);

        return property ?? throw new NotFoundException("Property", request.PropertyId.ToString("D"));
    }
}
