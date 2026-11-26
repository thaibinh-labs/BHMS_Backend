using BHMS_Backend.Application.Access;
using BHMS_Backend.Application.Common.Pagination;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Common.Interfaces;

/// <summary>
/// The Identity-backed access data. Writes join the caller's transaction and are saved only by
/// <see cref="SaveChangesAsync"/>; the decisions stay with the Access use cases.
/// </summary>
public interface IAccessStore
{
    Task LockUsersAsync(IEnumerable<Guid> userIds, CancellationToken cancellationToken);

    Task LockRolesAsync(IEnumerable<Guid> roleIds, bool write, CancellationToken cancellationToken);

    /// <summary>Throws when no transaction is open; access writes must never commit on their own.</summary>
    void RequireTransaction();

    Task<AccessUserState?> GetUserAsync(Guid userId, CancellationToken cancellationToken);

    Task<UserAccessDto?> GetUserAccessAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>A member's access at a Property, read whatever the member's account status.</summary>
    Task<Result<PropertyAccess>> GetMemberAccessAsync(
        Guid userId,
        Guid propertyId,
        CancellationToken cancellationToken
    );

    Task<bool> HasAnyAccessAsync(Guid userId, CancellationToken cancellationToken);

    Task<MembershipState?> GetMembershipAsync(
        Guid userId,
        Guid propertyId,
        CancellationToken cancellationToken
    );

    Task<IReadOnlyList<MembershipState>> GetActiveMembershipsAsync(
        Guid userId,
        CancellationToken cancellationToken
    );

    Task<IReadOnlyList<MembershipState>> GetActiveRoleMembershipsAsync(
        Guid roleId,
        CancellationToken cancellationToken
    );

    Task<IReadOnlyList<Guid>> GetActiveGlobalRoleUsersAsync(
        Guid roleId,
        CancellationToken cancellationToken
    );

    Task<IReadOnlyCollection<string>> GetActiveGrantsAsync(
        Guid userId,
        Guid propertyId,
        CancellationToken cancellationToken
    );

    Task<PropertyStatus?> GetPropertyStatusAsync(
        Guid propertyId,
        CancellationToken cancellationToken
    );

    /// <summary>A role, judged for membership eligibility at <c>assignableAt</c> when given.</summary>
    Task<AccessRoleState?> GetRoleAsync(
        Guid roleId,
        Guid? assignableAt,
        CancellationToken cancellationToken
    );

    Task<IReadOnlyCollection<string>> GetRoleCapabilitiesAsync(
        Guid roleId,
        CancellationToken cancellationToken
    );

    Task<IReadOnlyCollection<RoleAccessDto>> ListRolesAsync(
        Guid? propertyId,
        CancellationToken cancellationToken
    );

    Task<Result<PagedResult<AccessUserSummaryDto>>> ListUsersAsync(
        Guid? propertyId,
        string? search,
        PageRequest page,
        CancellationToken cancellationToken
    );

    Task UpsertMembershipAsync(
        Guid actorId,
        Guid userId,
        Guid propertyId,
        Guid roleId,
        CancellationToken cancellationToken
    );

    /// <summary>Ends a membership and its grants.</summary>
    Task EndMembershipAsync(
        Guid actorId,
        Guid userId,
        Guid propertyId,
        CancellationToken cancellationToken
    );

    Task ReplaceGrantsAsync(
        Guid actorId,
        Guid userId,
        Guid propertyId,
        IReadOnlyCollection<string> grants,
        CancellationToken cancellationToken
    );

    Task SetGlobalOwnerAsync(Guid userId, bool isOwner, CancellationToken cancellationToken);

    /// <returns>The new role's version, or the Identity rejection.</returns>
    Task<Result<Guid>> CreateRoleAsync(
        Guid roleId,
        Guid propertyId,
        string name,
        IReadOnlyCollection<string> capabilities,
        CancellationToken cancellationToken
    );

    /// <returns>The role's new version.</returns>
    Task<Guid> UpdateRoleAsync(
        Guid roleId,
        IReadOnlyCollection<string> capabilities,
        bool isActive,
        CancellationToken cancellationToken
    );

    /// <summary>Rotates the user's access version and security stamp, signing them out.</summary>
    Task InvalidateAsync(Guid userId, Guid actorId, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
