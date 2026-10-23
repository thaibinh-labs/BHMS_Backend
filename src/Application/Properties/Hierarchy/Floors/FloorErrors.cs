using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Properties.Messages;

namespace BHMS_Backend.Application.Properties.Hierarchy.Floors;

internal static class FloorErrors
{
    internal static ApplicationError DuplicateCode() =>
        ApplicationErrors.Duplicate(
            PropertyMessages.DuplicateFloorCode,
            AuditReasonCode.FloorDuplicateCode
        );

    internal static ApplicationError ParentsInactive() =>
        ApplicationErrors.Lifecycle(
            PropertyMessages.FloorParentsInactive,
            AuditReasonCode.HierarchyParentInactive
        );

    internal static ApplicationError ActiveRooms() =>
        ApplicationErrors.Lifecycle(
            PropertyMessages.FloorActiveRooms,
            AuditReasonCode.HierarchyActiveDescendants
        );

    internal static ApplicationError InvalidTransition() =>
        ApplicationErrors.Lifecycle(
            PropertyMessages.FloorLifecycleConflict,
            AuditReasonCode.FloorLifecycleConflict
        );
}
