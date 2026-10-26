using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Audit;

public interface IAuditReadStore
{
    Task<AuditIdentityResult> ReadCurrentIdentitiesAsync(
        AuditIdentityBatch batch,
        CancellationToken cancellationToken
    );

    Task<IReadOnlyList<AuditSummaryDto>> ReadEventsAsync(
        PropertyScope scope,
        AuditFilters filters,
        AuditCursor? cursor,
        CancellationToken cancellationToken
    );

    Task<AuditStoredDetail?> ReadDetailAsync(
        PropertyScope scope,
        Guid eventId,
        CancellationToken cancellationToken
    );

    Task<IReadOnlyList<AuditActorDto>> ReadActorsAsync(
        PropertyScope scope,
        AuditFilters filters,
        AuditCursor? cursor,
        CancellationToken cancellationToken
    );
}
