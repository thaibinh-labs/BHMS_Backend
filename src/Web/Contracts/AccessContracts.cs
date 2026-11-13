using System.Text.Json.Serialization;

namespace BHMS_Backend.Web.Contracts;

public sealed record ReplaceUserAccessRequest(
    [property: JsonRequired] Guid AccessVersion,
    [property: JsonRequired] bool IsGlobalOwner,
    [property: JsonRequired] IReadOnlyCollection<PropertyAccessAssignmentContract> Assignments
);

public sealed record ReplaceMemberAccessRequest(
    [property: JsonRequired] Guid AccessVersion,
    Guid? RoleId,
    [property: JsonRequired] IReadOnlyCollection<string> ExtraCapabilities
);

public sealed record CreatePropertyRoleRequest(
    [property: JsonRequired] string Name,
    [property: JsonRequired] IReadOnlyCollection<string> Capabilities
);

public sealed record UpdateRoleRequest(
    [property: JsonRequired] Guid Version,
    [property: JsonRequired] bool IsActive,
    [property: JsonRequired] IReadOnlyCollection<string> Capabilities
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
