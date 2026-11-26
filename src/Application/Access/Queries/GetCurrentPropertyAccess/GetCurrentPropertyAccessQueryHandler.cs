using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Access;

public sealed class GetCurrentPropertyAccessQueryHandler(IUser user, IAccessReader reader)
    : IRequestHandler<GetCurrentPropertyAccessQuery, Result<PropertyAccess>>
{
    public Task<Result<PropertyAccess>> Handle(
        GetCurrentPropertyAccessQuery request,
        CancellationToken cancellationToken
    ) =>
        user.Id is { } userId
            ? reader.GetPropertyAccessAsync(userId, request.PropertyId, cancellationToken)
            : Task.FromResult(Result<PropertyAccess>.Failure(ApplicationErrors.Unauthenticated()));
}
