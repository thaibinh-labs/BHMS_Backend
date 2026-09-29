using BHMS_Backend.Application.Common.Models;
using BHMS_Backend.Application.Common.Auditing;

namespace BHMS_Backend.Application.Common.Interfaces;

public interface IAccessService
{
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

    Task<(Result Result, Guid RoleId)> CreateRoleAsync(
        Guid actorUserId,
        string roleName,
        IReadOnlyCollection<string> capabilities,
        CancellationToken cancellationToken = default);

    Task<Result> SetRoleCapabilitiesAsync(
        Guid actorUserId,
        Guid roleId,
        IReadOnlyCollection<string> capabilities,
        CancellationToken cancellationToken = default);

    Task<Result> SetUserRolesAsync(
        Guid actorUserId,
        Guid userId,
        IReadOnlyCollection<Guid> roleIds,
        CancellationToken cancellationToken = default);

    Task<Result> SetUserPropertyScopesAsync(
        Guid actorUserId,
        Guid userId,
        IReadOnlyCollection<Guid> propertyIds,
        CancellationToken cancellationToken = default);
}
