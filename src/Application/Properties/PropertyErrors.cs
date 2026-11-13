using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Properties.Messages;

namespace BHMS_Backend.Application.Properties;

internal static class PropertyErrors
{
    internal static ApplicationError DuplicateCode() =>
        ApplicationErrors.Duplicate(
            PropertyMessages.DuplicatePropertyCode,
            AuditReasonCode.PropertyDuplicateCode
        );

    internal static ApplicationError ActiveDescendants() =>
        ApplicationErrors.Lifecycle(
            PropertyMessages.PropertyActiveDescendants,
            AuditReasonCode.HierarchyActiveDescendants
        );

    internal static ApplicationError InvalidTransition() =>
        ApplicationErrors.Lifecycle(
            PropertyMessages.PropertyLifecycleConflict,
            AuditReasonCode.PropertyLifecycleConflict
        );
}
