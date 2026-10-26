using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Audit;

[Authorize(Capabilities.AuditRead, AuthorizationScope.PropertyCollection)]
public sealed record GetAuditActorsQuery(
    Guid? PropertyId = null,
    DateTimeOffset? FromUtc = null,
    DateTimeOffset? ToUtc = null,
    string? Search = null,
    int? Limit = null,
    string? Cursor = null
) : IRequest<Result<AuditPage<AuditActorDto>>>
{
    public AuditFilters ToFilters() =>
        new(PropertyId: PropertyId, FromUtc: FromUtc, ToUtc: ToUtc, Limit: Limit, Search: Search);
}
