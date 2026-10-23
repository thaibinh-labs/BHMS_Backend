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
            ? Result.Failure(AccessErrors.LastActiveOwner())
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
            : Result.Failure(AccessErrors.ProtectedOwnerInvariant());
}
