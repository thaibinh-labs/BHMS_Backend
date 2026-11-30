using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Access;

public sealed record UserAccessDto(
    Guid UserId,
    Guid AccessVersion,
    bool IsGlobalOwner,
    IReadOnlyCollection<PropertyAccessAssignment> Assignments
);

public sealed record RoleDto(string Name, IReadOnlyCollection<string> Capabilities);

public sealed record AccessUserSummaryDto(
    Guid Id,
    string DisplayName,
    bool IsActive,
    bool IsGlobalOwner
);
