using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Properties.Messages;

namespace BHMS_Backend.Application.Properties.Hierarchy.Buildings;

internal static class BuildingErrors
{
    internal static ApplicationError DuplicateCode() =>
        ApplicationErrors.Duplicate(
            PropertyMessages.DuplicateBuildingCode,
            AuditReasonCode.BuildingDuplicateCode
        );

    internal static ApplicationError ParentInactive() =>
        ApplicationErrors.Lifecycle(
            PropertyMessages.BuildingParentInactive,
            AuditReasonCode.HierarchyParentInactive
        );

    internal static ApplicationError ActiveDescendants() =>
        ApplicationErrors.Lifecycle(
            PropertyMessages.BuildingActiveDescendants,
            AuditReasonCode.HierarchyActiveDescendants
        );

    internal static ApplicationError InvalidTransition() =>
        ApplicationErrors.Lifecycle(
            PropertyMessages.BuildingLifecycleConflict,
            AuditReasonCode.BuildingLifecycleConflict
        );
}
