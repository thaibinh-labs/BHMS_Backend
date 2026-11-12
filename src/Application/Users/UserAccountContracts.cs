using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Users;

public sealed record UserProfile(string LoginIdentifier, string DisplayName);

public sealed record InitialCredentials(string InitialPassword);

public sealed record InitialUserAccess(
    bool IsGlobalOwner,
    IReadOnlyCollection<PropertyAccessAssignment> Assignments
);

public sealed record UserAccountDto(
    Guid Id,
    string LoginIdentifier,
    string DisplayName,
    bool IsActive,
    bool IsGlobalOwner,
    Guid AccessVersion,
    IReadOnlyCollection<PropertyAccessAssignment> Assignments,
    DateTimeOffset? CreatedAtUtc,
    Guid? CreatedByUserId,
    DateTimeOffset? LastModifiedAtUtc,
    Guid? LastModifiedByUserId
);

public sealed record CurrentUserDto(
    Guid Id,
    string DisplayName,
    bool IsActive,
    bool HasGlobalPropertyAccess,
    IReadOnlyList<string> GlobalCapabilities,
    Guid AccessVersion
);
