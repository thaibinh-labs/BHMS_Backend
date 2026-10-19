using BHMS_Backend.Application.Access;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Pagination;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Common.Interfaces;

public interface IAccessService
{
    Task<bool> HasProtectedOwnerAssignmentAsync(
        Guid userId,
        CancellationToken cancellationToken = default
    );

    Task<int> CountActiveOwnersAsync(CancellationToken cancellationToken = default);

    Task<bool> HasReadableMembershipAsync(
        Guid userId,
        CancellationToken cancellationToken = default
    );

    // Participates in the caller's account-creation transaction; never commits independently.
    Task<Result> InitializeUserAccessAsync(
        Guid actorId,
        Guid userId,
        bool isOwner,
        IReadOnlyCollection<PropertyAccessAssignment> assignments,
        CancellationToken cancellationToken = default
    );

    Task<Result<PropertyAccess>> GetPropertyAccessAsync(
        Guid userId,
        Guid propertyId,
        CancellationToken cancellationToken = default
    );

    Task<PropertyScope> GetPropertyScopeAsync(
        Guid userId,
        string capability,
        CancellationToken cancellationToken = default
    );

    Task<Result<UserAccessDto>> GetUserAccessAsync(
        Guid actorId,
        Guid userId,
        CancellationToken cancellationToken = default
    );

    Task<Result<PropertyAccess>> GetMemberAccessAsync(
        Guid actorId,
        Guid propertyId,
        Guid userId,
        CancellationToken cancellationToken = default
    );

    Task<Result<UserAccessDto>> SetUserAccessAsync(
        Guid actorId,
        Guid userId,
        Guid version,
        bool isOwner,
        IReadOnlyCollection<PropertyAccessAssignment> assignments,
        CancellationToken cancellationToken = default
    );

    Task<Result<PropertyAccess>> SetMemberAccessAsync(
        Guid actorId,
        Guid propertyId,
        Guid userId,
        Guid version,
        Guid? roleId,
        IReadOnlyCollection<string> grants,
        CancellationToken cancellationToken = default
    );

    Task<Result<RoleAccessDto>> CreatePropertyRoleAsync(
        Guid actorId,
        Guid propertyId,
        string name,
        IReadOnlyCollection<string> capabilities,
        CancellationToken cancellationToken = default
    );

    Task<Result<RoleAccessDto>> UpdateRoleAsync(
        Guid actorId,
        Guid roleId,
        Guid version,
        IReadOnlyCollection<string> capabilities,
        bool isActive,
        CancellationToken cancellationToken = default
    );

    Task<Result<RoleAccessDto>> UpdateScopedRoleAsync(
        Guid actorId,
        Guid? propertyId,
        Guid roleId,
        Guid version,
        IReadOnlyCollection<string> capabilities,
        bool isActive,
        CancellationToken cancellationToken = default
    );

    Task<Result<IReadOnlyCollection<RoleAccessDto>>> GetRolesAsync(
        Guid actorId,
        Guid? propertyId,
        CancellationToken cancellationToken = default
    );

    Task<Result<PagedResult<AccessUserSummaryDto>>> GetUsersAsync(
        Guid actorId,
        Guid? propertyId,
        string? search,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default
    );

    Task<Guid> GetAccessVersionAsync(Guid userId, CancellationToken cancellationToken = default);

    Task<Result> ResetDevelopmentAccessAsync(
        Guid actorId,
        CancellationToken cancellationToken = default
    );

    Task<IReadOnlySet<string>> GetCapabilitiesAsync(
        Guid userId,
        CancellationToken cancellationToken = default
    );

    Task<AuditActorSnapshot> GetAccessSnapshotAsync(
        Guid userId,
        CancellationToken cancellationToken = default
    );

    Task<bool> HasGlobalPropertyAccessAsync(
        Guid userId,
        CancellationToken cancellationToken = default
    );

    Task<bool> HasCapabilityAsync(
        Guid userId,
        string capability,
        CancellationToken cancellationToken = default
    );
}
