using BHMS_Backend.Application.Access;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Pagination;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using MediatR;
using Microsoft.Extensions.DependencyInjection;

namespace BHMS_Backend.Application.FunctionalTests.Support;

/// <summary>
/// Sends the Access administration requests as a given actor, through the whole MediatR pipeline
/// as the HTTP routes do. Extensions on <see cref="IAccessReader"/> so existing arrangements keep
/// one access handle for reading and administering.
/// </summary>
internal static class AccessAdministrationTestClient
{
    public static Task<Result<UserAccessDto>> SetUserAccessAsync(
        this IAccessReader _,
        Guid actorId,
        Guid userId,
        Guid version,
        bool isOwner,
        IReadOnlyCollection<PropertyAccessAssignment> assignments,
        CancellationToken cancellationToken = default
    ) =>
        SendAsAsync(
            actorId,
            new ReplaceUserAccessCommand(userId, version, isOwner, assignments),
            cancellationToken
        );

    public static async Task<Result<PropertyAccess>> SetMemberAccessAsync(
        this IAccessReader _,
        Guid actorId,
        Guid propertyId,
        Guid userId,
        Guid version,
        Guid? roleId,
        IReadOnlyCollection<string> grants,
        CancellationToken cancellationToken = default
    )
    {
        var result = await SendAsAsync(
            actorId,
            new ReplaceMemberAccessCommand(propertyId, userId, version, roleId, grants),
            cancellationToken
        );
        return result.IsFailure
            ? Result<PropertyAccess>.Failure(result.Error)
            : Result<PropertyAccess>.Success(result.Value.Access);
    }

    public static Task<Result<RoleAccessDto>> CreatePropertyRoleAsync(
        this IAccessReader _,
        Guid actorId,
        Guid propertyId,
        string name,
        IReadOnlyCollection<string> capabilities,
        CancellationToken cancellationToken = default
    ) =>
        SendAsAsync(
            actorId,
            new CreatePropertyRoleCommand(propertyId, name, capabilities),
            cancellationToken
        );

    public static Task<Result<RoleAccessDto>> UpdateScopedRoleAsync(
        this IAccessReader _,
        Guid actorId,
        Guid? propertyId,
        Guid roleId,
        Guid version,
        IReadOnlyCollection<string> capabilities,
        bool isActive,
        CancellationToken cancellationToken = default
    ) =>
        propertyId is { } id
            ? SendAsAsync(
                actorId,
                new UpdatePropertyRoleCommand(id, roleId, version, capabilities, isActive),
                cancellationToken
            )
            : SendAsAsync(
                actorId,
                new UpdateRoleCommand(roleId, version, capabilities, isActive),
                cancellationToken
            );

    public static Task<Result<IReadOnlyCollection<RoleAccessDto>>> GetRolesAsync(
        this IAccessReader _,
        Guid actorId,
        Guid? propertyId,
        CancellationToken cancellationToken = default
    ) =>
        propertyId is { } id
            ? SendAsAsync(actorId, new GetPropertyRolesQuery(id), cancellationToken)
            : SendAsAsync(actorId, new GetRolesQuery(), cancellationToken);

    public static Task<Result<PagedResult<AccessUserSummaryDto>>> GetUsersAsync(
        this IAccessReader _,
        Guid actorId,
        Guid? propertyId,
        string? search,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default
    ) =>
        propertyId is { } id
            ? SendAsAsync(
                actorId,
                new GetPropertyMembersQuery(id, search, page, pageSize),
                cancellationToken
            )
            : SendAsAsync(
                actorId,
                new GetAccessUsersQuery(search, page, pageSize),
                cancellationToken
            );

    public static Task<Result<UserAccessDto>> GetUserAccessAsync(
        this IAccessReader _,
        Guid actorId,
        Guid userId,
        CancellationToken cancellationToken = default
    ) => SendAsAsync(actorId, new GetUserAccessQuery(userId), cancellationToken);

    public static async Task<TResponse> SendAsAsync<TResponse>(
        Guid actorId,
        IRequest<TResponse> request,
        CancellationToken cancellationToken = default
    )
    {
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        return await SendInScopeAsync(scope.ServiceProvider, actorId, request, cancellationToken);
    }

    /// <summary>Sends within a scope the test prepared, such as one of its own host.</summary>
    public static Task<TResponse> SendInScopeAsync<TResponse>(
        IServiceProvider scopedServices,
        Guid actorId,
        IRequest<TResponse> request,
        CancellationToken cancellationToken = default
    )
    {
        ((TestCurrentUser)scopedServices.GetRequiredService<IUser>()).OverrideId = actorId;
        return scopedServices.GetRequiredService<ISender>().Send(request, cancellationToken);
    }
}
