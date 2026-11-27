using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Properties.Commands.UpdateProperty;

[Audited(AuditAction.UpdateProperty)]
[Authorize(Capabilities.PropertyManage, AuthorizationScope.Property)]
public sealed record UpdatePropertyCommand(
    Guid PropertyId,
    string Name,
    string? Address,
    string? Description,
    uint Version
) : IRequest<Result<PropertyDto>>, IPropertyRequest, ITransactionalRequest;
