using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Tenants.Messages;

namespace BHMS_Backend.Application.Tenants;

internal static class TenantErrors
{
    /// <summary>Identical whether or not the caller can see the existing Tenant.</summary>
    internal static ApplicationError DuplicateDocument() =>
        ApplicationErrors.Duplicate(
            TenantMessages.DuplicateDocumentNumber,
            AuditReasonCode.TenantDuplicateDocument
        );

    internal static ApplicationError AlreadyLinked() =>
        ApplicationErrors.Lifecycle(
            TenantMessages.TenantAlreadyLinked,
            AuditReasonCode.TenantAlreadyLinked
        );

    internal static ApplicationError LastLink() =>
        ApplicationErrors.Lifecycle(
            TenantMessages.LastLinkCannotEnd,
            AuditReasonCode.TenantLastLink
        );

    /// <summary>A shared profile is the Owner's to change, whatever the staff's capabilities.</summary>
    internal static ApplicationError OwnerOnly() =>
        ApplicationErrors.Forbidden(AuditReasonCode.TenantOwnerOnly);

    internal static ApplicationError InUse() =>
        ApplicationErrors.Lifecycle(TenantMessages.TenantInUse, AuditReasonCode.TenantInUse);

    internal static ApplicationError HasActiveRole() =>
        ApplicationErrors.Lifecycle(
            TenantMessages.TenantHasActiveRole,
            AuditReasonCode.TenantHasActiveRole
        );

    /// <summary>Clearing both phone and email would leave a Contract without its main contact.</summary>
    internal static ApplicationError PrimaryContactRequired() =>
        ApplicationErrors.Validation(
            TenantFields.Phone,
            TenantMessages.PrimaryContactRequired,
            AuditReasonCode.TenantPrimaryContact
        );

    internal static ApplicationError NoIdentityDocument() =>
        ApplicationErrors.Lifecycle(
            TenantMessages.IdentityDocumentRequired,
            AuditReasonCode.TenantNoDocument
        );
}
