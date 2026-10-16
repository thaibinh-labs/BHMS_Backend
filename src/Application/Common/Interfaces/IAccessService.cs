using BHMS_Backend.Application.Common.Pagination;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Models;

namespace BHMS_Backend.Application.Common.Interfaces;

public interface IAccessService
{
    Task<bool> HasProtectedOwnerAssignmentAsync(
        Guid userId,
        CancellationToken cancellationToken = default);

    Task<int> CountActiveOwnersAsync(CancellationToken cancellationToken = default);

    Task<bool> HasReadableMembershipAsync(
        Guid userId,
        CancellationToken cancellationToken = default);

    // Participates in the caller's account-creation transaction; never commits independently.
    Task InitializeUserAccessAsync(
        Guid actorId,
        Guid userId,
        bool isOwner,
        IReadOnlyCollection<PropertyAccessAssignment> assignments,
        CancellationToken cancellationToken = default);

    Task<PropertyAccess> GetPropertyAccessAsync(
        Guid userId,
        Guid propertyId,
        CancellationToken cancellationToken = default);

    Task<PropertyScope> GetPropertyScopeAsync(
        Guid userId,
        string capability,
        CancellationToken cancellationToken = default);

    Task<UserAccessDocument> GetUserAccessAsync(
        Guid actorId,
        Guid userId,
        CancellationToken cancellationToken = default);

    Task<PropertyAccess> GetMemberAccessAsync(
        Guid actorId,
        Guid propertyId,
        Guid userId,
        CancellationToken cancellationToken = default);

    Task<UserAccessDocument> SetUserAccessAsync(
        Guid actorId,
        Guid userId,
        Guid version,
        bool isOwner,
        IReadOnlyCollection<PropertyAccessAssignment> assignments,
        CancellationToken cancellationToken = default);

    Task<PropertyAccess> SetMemberAccessAsync(
        Guid actorId,
        Guid propertyId,
        Guid userId,
        Guid version,
        Guid? roleId,
        IReadOnlyCollection<string> grants,
        CancellationToken cancellationToken = default);

    Task<RoleAccessDocument> CreatePropertyRoleAsync(
        Guid actorId,
        Guid propertyId,
        string name,
        IReadOnlyCollection<string> capabilities,
        CancellationToken cancellationToken = default);

    Task<RoleAccessDocument> UpdateRoleAsync(
        Guid actorId,
        Guid roleId,
        Guid version,
        IReadOnlyCollection<string> capabilities,
        bool isActive,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyCollection<RoleAccessDocument>> GetRolesAsync(
        Guid actorId,
        Guid? propertyId,
        CancellationToken cancellationToken = default);

    Task<PagedResult<AccessUserItem>> GetUsersAsync(Guid actorId, Guid? propertyId, string? search,
        int page, int pageSize, CancellationToken cancellationToken = default);

    Task<Guid> GetAccessVersionAsync(
        Guid userId,
        CancellationToken cancellationToken = default);

    Task ResetDevelopmentAccessAsync(
        Guid actorId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlySet<string>> GetCapabilitiesAsync(
        Guid userId,
        CancellationToken cancellationToken = default);

    Task<AuditActorSnapshot> GetAccessSnapshotAsync(
        Guid userId,
        CancellationToken cancellationToken = default);

    Task<bool> HasGlobalPropertyAccessAsync(
        Guid userId,
        CancellationToken cancellationToken = default);

    Task<bool> HasCapabilityAsync(
        Guid userId,
        string capability,
        CancellationToken cancellationToken = default);

}
