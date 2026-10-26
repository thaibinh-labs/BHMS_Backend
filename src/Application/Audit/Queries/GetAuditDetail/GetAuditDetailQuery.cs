using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Audit;

[Authorize(Capabilities.AuditRead, AuthorizationScope.PropertyCollection)]
public sealed record GetAuditDetailQuery(Guid EventId) : IRequest<Result<AuditDetailDto>>;
