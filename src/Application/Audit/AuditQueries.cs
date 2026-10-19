using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Audit;

[Authorize(Capabilities.AuditRead, AuthorizationScope.PropertyCollection)]
public sealed record GetAuditEventsQuery(
    Guid? PropertyId = null,
    Guid? ActorId = null,
    string? ActorKind = null,
    string? Action = null,
    string? ResourceType = null,
    Guid? ResourceId = null,
    string? Outcome = null,
    string? ReasonCode = null,
    string? WorkflowReference = null,
    DateTimeOffset? FromUtc = null,
    DateTimeOffset? ToUtc = null,
    int? Limit = null,
    string? Cursor = null
) : IRequest<Result<AuditPage<AuditSummaryDto>>>
{
    public AuditFilters ToFilters() =>
        new(
            PropertyId,
            ActorId,
            ActorKind,
            Action,
            ResourceType,
            ResourceId,
            Outcome,
            ReasonCode,
            WorkflowReference,
            FromUtc,
            ToUtc,
            Limit
        );
}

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

[Authorize(Capabilities.AuditRead, AuthorizationScope.PropertyCollection)]
public sealed record GetAuditDetailQuery(Guid EventId) : IRequest<Result<AuditDetailDto>>;

[Authorize(Capabilities.AuditRead, AuthorizationScope.PropertyCollection)]
public sealed record GetAuditFilterOptionsQuery : IRequest<Result<AuditFilterOptionsDto>>;
