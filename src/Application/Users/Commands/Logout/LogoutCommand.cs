using BHMS_Backend.Application.Common.Results;

namespace BHMS_Backend.Application.Users;

public sealed record LogoutCommand : IRequest<Result>;
