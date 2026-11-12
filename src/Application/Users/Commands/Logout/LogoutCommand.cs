using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;

namespace BHMS_Backend.Application.Users;

public sealed record LogoutCommand : IRequest<Result>;

public sealed class LogoutCommandHandler(IUser currentUser, IIdentityService identity)
    : IRequestHandler<LogoutCommand, Result>
{
    public Task<Result> Handle(LogoutCommand request, CancellationToken cancellationToken) =>
        currentUser.Id is { } userId
            ? identity.InvalidateSessionsAsync(userId, cancellationToken)
            : Task.FromResult(Result.Failure(ApplicationErrors.Unauthenticated()));
}
