using BHMS_Backend.Application.Access;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Infrastructure.Data;
using BHMS_Backend.Infrastructure.Identity;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace BHMS_Backend.Application.FunctionalTests.Support;

/// <summary>
/// The Access administration handlers built by hand around one scope, so a test can swap the audit
/// service or the user manager for a failing one. Calls the handlers directly, after the pipeline.
/// </summary>
internal sealed class ComposedAccess : IAccessReader
{
    private readonly AccessReader _reader;
    private readonly AccessStore _store;
    private readonly AccessMutationRunner _mutations;
    private readonly AccessAssignments _assignments;

    public ComposedAccess(
        IServiceProvider services,
        IAuditService audit,
        UserManager<ApplicationUser>? userManager = null
    )
    {
        var context = services.GetRequiredService<ApplicationDbContext>();
        var classifier = services.GetRequiredService<IDatabaseExceptionClassifier>();
        _reader = new AccessReader(context);
        _store = new AccessStore(
            context,
            _reader,
            services.GetRequiredService<RoleManager<ApplicationRole>>(),
            userManager ?? services.GetRequiredService<UserManager<ApplicationUser>>(),
            services.GetRequiredService<TimeProvider>()
        );
        _mutations = new AccessMutationRunner(
            _reader,
            audit,
            classifier,
            new MutationExecutor(context, classifier, audit)
        );
        _assignments = new AccessAssignments(_store, _reader);
    }

    public Task<Result<UserAccessDto>> SetUserAccessAsync(
        Guid actorId,
        Guid userId,
        Guid version,
        bool isOwner,
        IReadOnlyCollection<PropertyAccessAssignment> assignments
    ) =>
        new ReplaceUserAccessCommandHandler(
            As(actorId),
            _store,
            _reader,
            _assignments,
            _mutations
        ).Handle(
            new ReplaceUserAccessCommand(userId, version, isOwner, assignments),
            CancellationToken.None
        );

    public async Task<Result<PropertyAccess>> SetMemberAccessAsync(
        Guid actorId,
        Guid propertyId,
        Guid userId,
        Guid version,
        Guid? roleId,
        IReadOnlyCollection<string> grants
    )
    {
        var result = await new ReplaceMemberAccessCommandHandler(
            As(actorId),
            _store,
            _reader,
            new NoAccountStore(),
            _assignments,
            _mutations
        ).Handle(
            new ReplaceMemberAccessCommand(propertyId, userId, version, roleId, grants),
            CancellationToken.None
        );
        return result.IsFailure
            ? Result<PropertyAccess>.Failure(result.Error)
            : Result<PropertyAccess>.Success(result.Value.Access);
    }

    public Task<Result<RoleAccessDto>> CreatePropertyRoleAsync(
        Guid actorId,
        Guid propertyId,
        string name,
        IReadOnlyCollection<string> capabilities
    ) =>
        new CreatePropertyRoleCommandHandler(As(actorId), _store, _mutations).Handle(
            new CreatePropertyRoleCommand(propertyId, name, capabilities),
            CancellationToken.None
        );

    public Task<Result<RoleAccessDto>> UpdateScopedRoleAsync(
        Guid actorId,
        Guid? propertyId,
        Guid roleId,
        Guid version,
        IReadOnlyCollection<string> capabilities,
        bool isActive
    )
    {
        var handler = new UpdateRoleCommandHandler(As(actorId), _store, _reader, _mutations);
        return propertyId is { } id
            ? handler.Handle(
                new UpdatePropertyRoleCommand(id, roleId, version, capabilities, isActive),
                CancellationToken.None
            )
            : handler.Handle(
                new UpdateRoleCommand(roleId, version, capabilities, isActive),
                CancellationToken.None
            );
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

    private static IUser As(Guid actorId) =>
        new TestCurrentUser(new HttpContextAccessor()) { OverrideId = actorId };

    // These tests read the member result's access, never its display name.
    private sealed class NoAccountStore : IUserAccountStore
    {
        public Task LockAsync(IEnumerable<Guid> userIds, CancellationToken cancellationToken) =>
            Task.CompletedTask;

        public Task<Application.Users.UserAccountSnapshot?> GetAsync(
            Guid userId,
            CancellationToken cancellationToken
        ) => Task.FromResult<Application.Users.UserAccountSnapshot?>(null);

        public Task<Result> UpdateAsync(
            Application.Users.UserAccountSnapshot account,
            Guid expectedVersion,
            CancellationToken cancellationToken
        ) => throw new NotSupportedException();
    }
}
