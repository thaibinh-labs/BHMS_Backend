using BHMS_Backend.Application.Common.Results;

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
}
