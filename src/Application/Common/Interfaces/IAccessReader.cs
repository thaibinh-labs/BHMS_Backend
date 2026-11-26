using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Common.Interfaces;

/// <summary>Reads a user's authority: what every module needs to authorize and scope its work.</summary>
public interface IAccessReader
{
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

    Task<Guid> GetAccessVersionAsync(Guid userId, CancellationToken cancellationToken = default);

    Task<bool> HasReadableMembershipAsync(
        Guid userId,
        CancellationToken cancellationToken = default
    );

    Task<int> CountActiveOwnersAsync(CancellationToken cancellationToken = default);

    Task<bool> HasProtectedOwnerAssignmentAsync(
        Guid userId,
        CancellationToken cancellationToken = default
    );
}
