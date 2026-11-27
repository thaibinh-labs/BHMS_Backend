using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Properties.Commands.SetPropertyStatus;

[Audited(AuditAction.DeactivateProperty, Reactivation = AuditAction.ReactivateProperty)]
[Authorize(Capabilities.PropertyCreate)]
public sealed record SetPropertyStatusCommand(
    Guid PropertyId,
    bool Reactivate,
    string Reason,
    uint Version
) : IRequest<Result<PropertyStatusDto>>, ITransactionalRequest;
