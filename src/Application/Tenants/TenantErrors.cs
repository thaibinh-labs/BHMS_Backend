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
}
