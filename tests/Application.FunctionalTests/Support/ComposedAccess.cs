using BHMS_Backend.Application.Access;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Infrastructure.Data;
using BHMS_Backend.Infrastructure.Identity;
using MediatR;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace BHMS_Backend.Application.FunctionalTests.Support;

/// <summary>
/// Sends Access administration through the pipeline in one caller-owned scope, so a test can swap
/// the audit service or arm the scope's user manager with a failing validator.
/// </summary>
internal sealed class ComposedAccess : IAccessReader
{
    private readonly IServiceProvider _services;
    private readonly IAuditService _audit;
    private readonly AccessReader _reader;

    // The user manager is the scope's own instance; a test arms it before sending.
    public ComposedAccess(
        IServiceProvider services,
        IAuditService audit,
        UserManager<ApplicationUser>? userManager = null
    )
    {
        _services = services;
        _audit = audit;
        _reader = new AccessReader(services.GetRequiredService<ApplicationDbContext>());
        if (
            userManager is not null
            && !ReferenceEquals(
                userManager,
                services.GetRequiredService<UserManager<ApplicationUser>>()
            )
        )
        {
            throw new ArgumentException("Pass the scope's own user manager.", nameof(userManager));
        }
    }

    public Task<Result<UserAccessDto>> SetUserAccessAsync(
        Guid actorId,
        Guid userId,
        Guid version,
        bool isOwner,
        IReadOnlyCollection<PropertyAccessAssignment> assignments
    )
    {
        ((TestCurrentUser)_services.GetRequiredService<IUser>()).OverrideId = actorId;
        var scoped = (TestAuditService)_services.GetRequiredService<IAuditService>();
        if (!ReferenceEquals(_audit, scoped))
        {
            scoped.Override = _audit;
        }
        return _services
            .GetRequiredService<ISender>()
            .Send(new ReplaceUserAccessCommand(userId, version, isOwner, assignments));
    }

    public Task<Result<PropertyAccess>> GetPropertyAccessAsync(
        Guid userId,
        Guid propertyId,
        CancellationToken cancellationToken = default
    ) => _reader.GetPropertyAccessAsync(userId, propertyId, cancellationToken);

    public Task<PropertyScope> GetPropertyScopeAsync(
        Guid userId,
        string capability,
        CancellationToken cancellationToken = default
    ) => _reader.GetPropertyScopeAsync(userId, capability, cancellationToken);

    public Task<AuditActorSnapshot> GetAccessSnapshotAsync(
        Guid userId,
        CancellationToken cancellationToken = default
    ) => _reader.GetAccessSnapshotAsync(userId, cancellationToken);

    public Task<bool> HasGlobalPropertyAccessAsync(
        Guid userId,
        CancellationToken cancellationToken = default
    ) => _reader.HasGlobalPropertyAccessAsync(userId, cancellationToken);

    public Task<bool> HasCapabilityAsync(
        Guid userId,
        string capability,
        CancellationToken cancellationToken = default
    ) => _reader.HasCapabilityAsync(userId, capability, cancellationToken);

    public Task<Guid> GetAccessVersionAsync(
        Guid userId,
        CancellationToken cancellationToken = default
    ) => _reader.GetAccessVersionAsync(userId, cancellationToken);

    public Task<bool> HasReadableMembershipAsync(
        Guid userId,
        CancellationToken cancellationToken = default
    ) => _reader.HasReadableMembershipAsync(userId, cancellationToken);

    public Task<int> CountActiveOwnersAsync(CancellationToken cancellationToken = default) =>
        _reader.CountActiveOwnersAsync(cancellationToken);

    public Task<bool> HasProtectedOwnerAssignmentAsync(
        Guid userId,
        CancellationToken cancellationToken = default
    ) => _reader.HasProtectedOwnerAssignmentAsync(userId, cancellationToken);
}
