using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Access;

public sealed record UserAccessDto(
    Guid UserId,
    Guid AccessVersion,
    bool IsGlobalOwner,
    IReadOnlyCollection<PropertyAccessAssignment> Assignments
);

public sealed record RoleAccessDto(
    Guid Id,
    string Name,
    Guid? PropertyId,
    bool IsActive,
    bool IsProtected,
    Guid Version,
    IReadOnlyCollection<string> Capabilities
);

public sealed record AccessUserSummaryDto(
    Guid Id,
    string DisplayName,
    bool IsActive,
    bool IsGlobalOwner
);

public sealed record MemberAccessDto(PropertyAccess Access, string DisplayName);
