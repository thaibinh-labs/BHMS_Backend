using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Users.Auditing;

namespace BHMS_Backend.Application.Users;

public sealed record ChangeOwnPasswordCommand(
    Guid AccessVersion,
    string CurrentPassword,
    string NewPassword
) : IRequest<Result>, IAuditedRequest, ITransactionalRequest
{
    public AuditOperationDefinition AuditOperation =>
        UserAuditDefinitions.For(AuditAction.ChangeUserPassword);

    public Guid? AuditResourceId => null;

    public bool AuditResourceIsActor => true;

    public Guid? AuditPropertyId => null;

    public string? AuditWorkflowReference => null;
}
