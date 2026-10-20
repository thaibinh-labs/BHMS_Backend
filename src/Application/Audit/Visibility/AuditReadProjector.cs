using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Audit.Visibility;

public sealed class AuditReadProjector(AuditContractCatalog catalog)
{
    public AuditSummaryDto Summary(AuditSummaryDto value) =>
        ProjectSummary(value, catalog.Find(value.Action, value.ResourceType));

    public Result<AuditDetailDto> Detail(AuditStoredDetail stored, AuditReaderContext reader)
    {
        // The caller has already scoped the event. Reject accidental reuse of another
        // Property's permission context without doing any additional I/O here.
        if (
            !reader.HasAuditAccess
            || !reader.IsOwner && reader.PropertyId != stored.Event.PropertyId
        )
        {
            return Result<AuditDetailDto>.Failure(ApplicationErrors.Forbidden());
        }

        var definition = catalog.Find(stored.Event.Action, stored.Event.ResourceType);
        var changes = stored
            .Changes.Select(change =>
            {
                var field = definition?.Fields.GetValueOrDefault(change.Name);
                var visible =
                    field is not null
                    && field.Visibility.Allows(reader)
                    && field.Accepts(change.Before)
                    && field.Accepts(change.After);

                return new AuditChangeDto(
                    change.Name,
                    visible ? change.Before : null,
                    visible ? change.After : null,
                    !visible
                );
            })
            .ToArray();

        var reasonVisible = definition is not null && definition.BusinessReason.Allows(reader);
        var actorVisible = definition is not null && catalog.ActorAccess.Allows(reader);
        var actor = stored.Actor with
        {
            Roles = stored
                .Actor.Roles.Select(role =>
                    role with
                    {
                        Name = actorVisible ? role.Name : string.Empty,
                    }
                )
                .ToArray(),
            Capabilities = actorVisible
                ? stored.Actor.Capabilities.Where(CapabilityCatalog.IsKnown).ToArray()
                : [],
        };
        var actorRedacted =
            !actorVisible && stored.Actor.Roles.Any(role => !string.IsNullOrEmpty(role.Name))
            || stored.Actor.Capabilities.Count != actor.Capabilities.Count;

        return Result<AuditDetailDto>.Success(
            new(
                ProjectSummary(stored.Event, definition),
                stored.RequiredCapability,
                actor,
                changes,
                reasonVisible ? stored.BusinessReason : null,
                stored.BusinessReason is not null && !reasonVisible,
                stored.TraceId,
                actorRedacted
            )
        );
    }

    private static AuditSummaryDto ProjectSummary(
        AuditSummaryDto value,
        AuditOperationDefinition? definition
    ) =>
        value with
        {
            ResourceReference = definition is { HasSafeResourceReference: true }
                ? value.ResourceReference
                : null,
        };
}
