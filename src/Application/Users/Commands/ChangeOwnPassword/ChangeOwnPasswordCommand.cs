using BHMS_Backend.Application.Common.Results;

namespace BHMS_Backend.Application.Users;

public sealed record ChangeOwnPasswordCommand(
    Guid AccessVersion,
    string CurrentPassword,
    string NewPassword
) : IRequest<Result>;
