using BHMS_Backend.Application.Common.Models;
using BHMS_Backend.Application.Common.Auditing;

namespace BHMS_Backend.Application.Common.Interfaces;

public interface IAccessService
{
    Task<IReadOnlySet<string>> GetCapabilitiesAsync(
        string userId,
        CancellationToken cancellationToken = default);

    Task<AuditActorSnapshot> GetAccessSnapshotAsync(
        string userId,
        CancellationToken cancellationToken = default);

    Task<bool> HasCapabilityAsync(
        string userId,
        string capability,
        CancellationToken cancellationToken = default);

    Task<(Result Result, string RoleId)> CreateRoleAsync(
        string actorUserId,
        string roleName,
        IReadOnlyCollection<string> capabilities,
        CancellationToken cancellationToken = default);

    Task<Result> SetRoleCapabilitiesAsync(
        string actorUserId,
        string roleId,
        IReadOnlyCollection<string> capabilities,
        CancellationToken cancellationToken = default);

    Task<Result> SetUserRolesAsync(
        string actorUserId,
        string userId,
        IReadOnlyCollection<string> roleIds,
        CancellationToken cancellationToken = default);
}
