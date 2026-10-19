namespace BHMS_Backend.Web.Contracts;

public sealed record UserProfileRequest(string LoginIdentifier, string DisplayName);

public sealed record InitialCredentialsRequest(string InitialPassword);

public sealed record InitialUserAccessRequest(
    bool IsGlobalOwner,
    IReadOnlyCollection<PropertyAccessAssignmentContract> Assignments
);

public sealed record PropertyAccessAssignmentContract(
    Guid PropertyId,
    Guid RoleId,
    IReadOnlyCollection<string> ExtraCapabilities
);

public sealed record CreateUserAccountRequest(
    UserProfileRequest Profile,
    InitialCredentialsRequest Credentials,
    InitialUserAccessRequest Access,
    string Reason
);

public sealed record ChangeOwnPasswordRequest(
    Guid AccessVersion,
    string CurrentPassword,
    string NewPassword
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
    Guid AccessVersion,
    string DisplayName,
    string Reason
);

public sealed record SetUserAccountStatusRequest(Guid AccessVersion, string Reason);

public sealed record ResetUserPasswordRequest(
    Guid AccessVersion,
    string NewPassword,
    string Reason
);
