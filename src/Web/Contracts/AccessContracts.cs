namespace BHMS_Backend.Web.Contracts;

public sealed record ReplaceUserAccessRequest(
    Guid AccessVersion,
    bool IsGlobalOwner,
    IReadOnlyCollection<PropertyAccessAssignmentContract> Assignments
);

public sealed record ReplaceMemberAccessRequest(
    Guid AccessVersion,
    Guid? RoleId,
    IReadOnlyCollection<string> ExtraCapabilities
);

public sealed record CreatePropertyRoleRequest(
    string Name,
    IReadOnlyCollection<string> Capabilities
);

public sealed record UpdateRoleRequest(
    Guid Version,
    bool IsActive,
    IReadOnlyCollection<string> Capabilities
);

public sealed record UserAccessResponse(
    Guid UserId,
    Guid AccessVersion,
    bool IsGlobalOwner,
    IReadOnlyCollection<PropertyAccessAssignmentContract> Assignments
);

public sealed record RoleAccessResponse(
    Guid Id,
    string Name,
    Guid? PropertyId,
    bool IsActive,
    bool IsProtected,
    Guid Version,
    IReadOnlyCollection<string> Capabilities
);

public sealed record AccessUserSummaryResponse(
    Guid Id,
    string DisplayName,
    bool IsActive,
    bool IsGlobalOwner
);

public sealed record PropertyAccessResponse(
    Guid PropertyId,
    Guid? RoleId,
    string? RoleName,
    IReadOnlyCollection<string> RoleCapabilities,
    IReadOnlyCollection<string> ExtraCapabilities,
    IReadOnlyCollection<string> EffectiveCapabilities,
    Guid AccessVersion,
    bool HasGlobalAccess
);

public sealed record MemberAccessResponse(
    Guid PropertyId,
    Guid? RoleId,
    string? RoleName,
    IReadOnlyCollection<string> RoleCapabilities,
    IReadOnlyCollection<string> ExtraCapabilities,
    IReadOnlyCollection<string> EffectiveCapabilities,
    Guid AccessVersion,
    bool HasGlobalAccess,
    string DisplayName
);

public sealed record CapabilityResponse(
    string Key,
    string Module,
    string Action,
    bool PropertyEligible
);
