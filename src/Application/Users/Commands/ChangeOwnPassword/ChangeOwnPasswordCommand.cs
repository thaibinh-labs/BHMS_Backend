using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;

namespace BHMS_Backend.Application.Users;

[Audited(AuditAction.ChangeUserPassword, ResourceIsActor = true)]
public sealed record ChangeOwnPasswordCommand(
    Guid AccessVersion,
    string CurrentPassword,
    string NewPassword
) : IRequest<Result>, ITransactionalRequest;
