using System.Text.Json.Serialization;

namespace BHMS_Backend.Web.Contracts;

public sealed record UserProfileRequest(
    [property: JsonRequired] string LoginIdentifier,
    [property: JsonRequired] string DisplayName
);

public sealed record InitialCredentialsRequest([property: JsonRequired] string InitialPassword);

public sealed record InitialUserAccessRequest(
    [property: JsonRequired] bool IsGlobalOwner,
    [property: JsonRequired] IReadOnlyCollection<PropertyAccessAssignmentContract> Assignments
);

public sealed record PropertyAccessAssignmentContract(
    [property: JsonRequired] Guid PropertyId,
    [property: JsonRequired] Guid RoleId,
    [property: JsonRequired] IReadOnlyCollection<string> ExtraCapabilities
);

public sealed record CreateUserAccountRequest(
    [property: JsonRequired] UserProfileRequest Profile,
    [property: JsonRequired] InitialCredentialsRequest Credentials,
    [property: JsonRequired] InitialUserAccessRequest Access,
    [property: JsonRequired] string Reason
);

public sealed record ChangeOwnPasswordRequest(
    [property: JsonRequired] Guid AccessVersion,
    [property: JsonRequired] string CurrentPassword,
    [property: JsonRequired] string NewPassword
);

public sealed record UserAccountResponse(
    Guid Id,
    string LoginIdentifier,
    string DisplayName,
    bool IsActive,
    bool IsGlobalOwner,
    Guid AccessVersion,
    IReadOnlyCollection<PropertyAccessAssignmentContract> Assignments,
    DateTimeOffset? CreatedAtUtc,
    Guid? CreatedByUserId,
    DateTimeOffset? LastModifiedAtUtc,
    Guid? LastModifiedByUserId
);

public sealed record UpdateUserAccountRequest(
    [property: JsonRequired] Guid AccessVersion,
    [property: JsonRequired] string DisplayName,
    [property: JsonRequired] string Reason
);

public sealed record SetUserAccountStatusRequest(
    [property: JsonRequired] Guid AccessVersion,
    [property: JsonRequired] string Reason
);

public sealed record ResetUserPasswordRequest(
    [property: JsonRequired] Guid AccessVersion,
    [property: JsonRequired] string NewPassword,
    [property: JsonRequired] string Reason
);
