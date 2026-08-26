using System.Reflection;
using BHMS_Backend.Application.Common.Exceptions;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Common.Behaviours;

public class AuthorizationBehaviour<TRequest, TResponse> : IPipelineBehavior<TRequest, TResponse> 
    where TRequest : notnull
{
    private readonly IUser _user;
    private readonly IAccessService _accessService;

    public AuthorizationBehaviour(
        IUser user,
        IAccessService accessService)
    {
        _user = user;
        _accessService = accessService;
    }

    public async Task<TResponse> Handle(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken cancellationToken)
    {
        var authorizeAttributes = request.GetType().GetCustomAttributes<AuthorizeAttribute>();

        if (authorizeAttributes.Any())
        {
            // Must be authenticated user
            if (_user.Id == null)
            {
                throw new UnauthorizedAccessException();
            }

            foreach (var attribute in authorizeAttributes)
            {
                if (!CapabilityCatalog.IsKnown(attribute.Capability))
                {
                    throw new ForbiddenAccessException();
                }

                if (!await _accessService.HasCapabilityAsync(
                        _user.Id,
                        attribute.Capability,
                        cancellationToken))
                {
                    throw new ForbiddenAccessException();
                }
            }
        }

        // User is authorized / authorization not required
        return await next();
    }
}
