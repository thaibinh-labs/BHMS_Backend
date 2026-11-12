using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Users;

// Acts only on the caller's own account, so it needs a signed-in user and no capability.
[AuthenticatedUser]
public sealed record ChangeOwnPasswordCommand(
    Guid AccessVersion,
    string CurrentPassword,
    string NewPassword
) : IRequest<Result>;
