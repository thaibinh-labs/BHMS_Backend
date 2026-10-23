using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Properties.Messages;

namespace BHMS_Backend.Application.Properties.Rooms;

internal static class RoomErrors
{
    internal static ApplicationError DuplicateCode() =>
        ApplicationErrors.Duplicate(
            PropertyMessages.DuplicateRoomCode,
            AuditReasonCode.RoomDuplicateCode
        );

    internal static ApplicationError AncestorsInactive() =>
        ApplicationErrors.Lifecycle(
            PropertyMessages.RoomAncestorsInactive,
            AuditReasonCode.HierarchyParentInactive
        );

    internal static ApplicationError InvalidTransition() =>
        ApplicationErrors.Lifecycle(
            PropertyMessages.RoomLifecycleConflict,
            AuditReasonCode.RoomLifecycleConflict
        );
}
