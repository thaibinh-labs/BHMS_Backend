using BHMS_Backend.Application.Common.Exceptions;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Properties.Commands.CreateProperty;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Properties.Queries.GetProperty;

public sealed class GetPropertyQueryHandler(
    IApplicationDbContext context,
    IUser currentUser,
    IPropertyScopeResolver scopeResolver)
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
            .Select(candidate => new CreatePropertyResult(
                candidate.Id,
                candidate.Code.Value,
                candidate.Name,
                candidate.Address,
                candidate.Description,
                candidate.Status.ToCanonicalValue(),
                candidate.Version))
            .SingleOrDefaultAsync(cancellationToken);

        return property ?? throw new NotFoundException("Property", request.PropertyId.ToString("D"));
    }
}
