namespace BHMS_Backend.Application.Access;

/// <summary>The account facts an access change checks.</summary>
public sealed record AccessUserState(Guid Id, bool IsActive, Guid AccessVersion);

public sealed record MembershipState(Guid UserId, Guid PropertyId, Guid RoleId, bool IsActive);

/// <summary>A role; IsAssignableAt says whether it can be a membership role at the Property asked for.</summary>
public sealed record AccessRoleState(
    Guid Id,
    string Name,
    Guid? PropertyId,
    bool IsDefault,
    bool IsProtected,
    bool IsActive,
    Guid AccessVersion,
    bool IsAssignableAt
);
