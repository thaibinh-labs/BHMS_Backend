using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Access;

public static class AccessPolicy
{
    public static Result PreserveLastOwner(
        bool targetActive,
        bool targetOwner,
        bool retainOwner,
        int activeOwners
    ) =>
        targetActive && targetOwner && !retainOwner && activeOwners <= 1
            ? Result.Failure(
                ApplicationErrors.Lifecycle(
                    "At least one active User must retain the protected Owner role.",
                    AuditReasonCode.LastActiveOwner
                )
            )
            : Result.Success();

    public static Result PreserveProtectedRole(
        bool isActive,
        IReadOnlyCollection<string> capabilities
    ) =>
        isActive
        && CapabilityCatalog.CriticalOwnerKeys.IsSubsetOf(
            capabilities.ToHashSet(StringComparer.Ordinal)
        )
            ? Result.Success()
            : Result.Failure(
                ApplicationErrors.Lifecycle(
                    "The protected Owner must remain active and retain critical administration capabilities.",
                    AuditReasonCode.ProtectedOwner
                )
            );
}
