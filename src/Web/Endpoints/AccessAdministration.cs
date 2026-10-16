using BHMS_Backend.Application.Common.Exceptions;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Pagination;
using BHMS_Backend.Application.Common.Security;
using FluentValidation.Results;
using Microsoft.AspNetCore.Mvc;

namespace BHMS_Backend.Web.Endpoints;

public sealed class AccessAdministration : IEndpointGroup
{
    public static string? RoutePrefix => "/api/v1";

    public static void Map(RouteGroupBuilder group)
    {
        Configure(group.MapGet("/users", Users));
        Configure(group.MapGet("/users/{userId:guid}/access", UserAccess));
        Configure(group.MapPut("/users/{userId:guid}/access", SetUserAccess));
        Configure(group.MapGet("/roles", Roles));
        Configure(group.MapPut("/roles/{roleId:guid}", SetGlobalRole));
        Configure(group.MapGet("/access/capabilities", Capabilities));
        Configure(group.MapGet("/properties/{propertyId:guid}/access", CurrentPropertyAccess));
        Configure(group.MapGet("/properties/{propertyId:guid}/users", Members));
        Configure(group.MapGet("/properties/{propertyId:guid}/users/{userId:guid}/access", MemberAccess));
        Configure(group.MapPut("/properties/{propertyId:guid}/users/{userId:guid}/access", SetMemberAccess));
        Configure(group.MapGet("/properties/{propertyId:guid}/roles", PropertyRoles));
        Configure(group.MapPost("/properties/{propertyId:guid}/roles", CreatePropertyRole));
        Configure(group.MapPut("/properties/{propertyId:guid}/roles/{roleId:guid}", SetPropertyRole));
    }

    private static void Configure(RouteHandlerBuilder endpoint)
    {
        endpoint.RequireAuthorization()
            .ProducesProblem(400)
            .ProducesProblem(401)
            .ProducesProblem(403)
            .ProducesProblem(404)
            .ProducesProblem(409);
    }

    private static Guid Actor(IUser user) => user.Id ?? throw new UnauthorizedAccessException();
    private static T Required<T>(T? value, string field)
        where T : class =>
        value ?? throw new ValidationException(
            [new ValidationFailure(field, "This field is required.")]);

    [EndpointSummary("List users")]
    [EndpointDescription("Searches and paginates user accounts available to global access administrators.")]
    public static Task<PagedResult<AccessUserItem>> Users(
        IUser user,
        IAccessService access,
        CancellationToken cancellationToken,
        [FromQuery] string? search = null,
        [FromQuery] int page = PaginationDefaults.Page,
        [FromQuery] int pageSize = PaginationDefaults.PageSize) =>
        access.GetUsersAsync(
            Actor(user),
            null,
            search,
            page,
            pageSize,
            cancellationToken);

    [EndpointSummary("List Property members")]
    [EndpointDescription("Searches and paginates users with an active membership in the specified Property. Results are scoped before counting and paging.")]
    public static Task<PagedResult<AccessUserItem>> Members(
        Guid propertyId,
        IUser user,
        IAccessService access,
        CancellationToken cancellationToken,
        [FromQuery] string? search = null,
        [FromQuery] int page = PaginationDefaults.Page,
        [FromQuery] int pageSize = PaginationDefaults.PageSize) =>
        access.GetUsersAsync(
            Actor(user),
            propertyId,
            search,
            page,
            pageSize,
            cancellationToken);

    [EndpointSummary("Get user access")]
    [EndpointDescription("Returns the user's global Owner status and complete set of Property role and extra-capability assignments.")]
    public static Task<UserAccessDocument> UserAccess(
        Guid userId,
        IUser user,
        IAccessService access,
        CancellationToken cancellationToken) =>
        access.GetUserAccessAsync(Actor(user), userId, cancellationToken);

    [EndpointSummary("Replace user access")]
    [EndpointDescription("Replaces the user's global Owner status and complete set of Property assignments using the expected access version.")]
    public static Task<UserAccessDocument> SetUserAccess(
        Guid userId,
        [FromBody] UserAccessWrite request,
        IUser user,
        IAccessService access,
        CancellationToken cancellationToken)
    {
        var assignments = Required(request.Assignments, "assignments");
        foreach (var assignment in assignments)
        {
            Required(Required(assignment, "assignments").ExtraCapabilities, "extraCapabilities");
        }

        return access.SetUserAccessAsync(
            Actor(user),
            userId,
            request.AccessVersion,
            request.IsGlobalOwner,
            assignments,
            cancellationToken);
    }

    [EndpointSummary("Get current Property access")]
    [EndpointDescription("Returns the authenticated user's role capabilities, extra capabilities, effective capabilities, and access version in the specified Property.")]
    public static Task<PropertyAccess> CurrentPropertyAccess(
        Guid propertyId,
        IUser user,
        IAccessService access,
        CancellationToken cancellationToken) =>
        access.GetPropertyAccessAsync(Actor(user), propertyId, cancellationToken);

    [EndpointSummary("Get member access")]
    [EndpointDescription("Returns a user's assigned role and effective capabilities in the specified Property.")]
    public static Task<PropertyAccess> MemberAccess(
        Guid propertyId,
        Guid userId,
        IUser user,
        IAccessService access,
        CancellationToken cancellationToken) =>
        access.GetMemberAccessAsync(Actor(user), propertyId, userId, cancellationToken);

    [EndpointSummary("Replace member access")]
    [EndpointDescription("Replaces a user's role and extra capabilities in the specified Property using the expected access version. A null role removes the membership.")]
    public static Task<PropertyAccess> SetMemberAccess(
        Guid propertyId,
        Guid userId,
        [FromBody] MemberAccessWrite request,
        IUser user,
        IAccessService access,
        CancellationToken cancellationToken) =>
        access.SetMemberAccessAsync(
            Actor(user),
            propertyId,
            userId,
            request.AccessVersion,
            request.RoleId,
            Required(request.ExtraCapabilities, "extraCapabilities"),
            cancellationToken);

    [EndpointSummary("List shared roles")]
    [EndpointDescription("Returns shared default roles available for global administration.")]
    public static Task<IReadOnlyCollection<RoleAccessDocument>> Roles(
        IUser user,
        IAccessService access,
        CancellationToken cancellationToken) =>
        access.GetRolesAsync(Actor(user), null, cancellationToken);

    [EndpointSummary("List Property roles")]
    [EndpointDescription("Returns the shared operational defaults and Property-local roles available in the specified Property.")]
    public static Task<IReadOnlyCollection<RoleAccessDocument>> PropertyRoles(
        Guid propertyId,
        IUser user,
        IAccessService access,
        CancellationToken cancellationToken) =>
        access.GetRolesAsync(Actor(user), propertyId, cancellationToken);

    [EndpointSummary("Create Property role")]
    [EndpointDescription("Creates a role owned by the specified Property with the provided capability set.")]
    public static Task<RoleAccessDocument> CreatePropertyRole(
        Guid propertyId,
        [FromBody] RoleCreate request,
        IUser user,
        IAccessService access,
        CancellationToken cancellationToken) =>
        access.CreatePropertyRoleAsync(
            Actor(user),
            propertyId,
            request.Name,
            Required(request.Capabilities, "capabilities"),
            cancellationToken);

    [EndpointSummary("Update shared role")]
    [EndpointDescription("Updates the active state and capabilities of a shared default role using its expected version.")]
    public static async Task<RoleAccessDocument> SetGlobalRole(
        Guid roleId,
        [FromBody] RoleWrite request,
        IUser user,
        IAccessService access,
        CancellationToken cancellationToken)
    {
        var roles = await access.GetRolesAsync(Actor(user), null, cancellationToken);
        if (roles.All(role => role.Id != roleId || role.PropertyId != null))
        {
            throw new NotFoundException("Role", roleId.ToString("D"));
        }

        return await access.UpdateRoleAsync(
            Actor(user),
            roleId,
            request.Version,
            Required(request.Capabilities, "capabilities"),
            request.IsActive,
            cancellationToken);
    }

    [EndpointSummary("Update Property role")]
    [EndpointDescription("Updates the active state and capabilities of a role owned by the specified Property using its expected version.")]
    public static async Task<RoleAccessDocument> SetPropertyRole(
        Guid propertyId,
        Guid roleId,
        [FromBody] RoleWrite request,
        IUser user,
        IAccessService access,
        CancellationToken cancellationToken)
    {
        var roles = await access.GetRolesAsync(Actor(user), propertyId, cancellationToken);
        if (roles.All(role => role.Id != roleId || role.PropertyId != propertyId))
        {
            throw new NotFoundException("Role", roleId.ToString("D"));
        }

        return await access.UpdateRoleAsync(
            Actor(user),
            roleId,
            request.Version,
            Required(request.Capabilities, "capabilities"),
            request.IsActive,
            cancellationToken);
    }

    [EndpointSummary("List capabilities")]
    [EndpointDescription("Returns the capability catalog, including whether each capability can be assigned to Property roles and grants.")]
    public static async Task<IReadOnlyCollection<CapabilityAccessItem>> Capabilities(
        IUser user,
        IAccessService access,
        CancellationToken cancellationToken)
    {
        await access.GetRolesAsync(Actor(user), null, cancellationToken);

        return CapabilityCatalog.All
            .Select(capability => new CapabilityAccessItem(
                capability.Key,
                capability.Module,
                capability.Action,
                CapabilityCatalog.IsPropertyEligible(capability.Key)))
            .ToArray();
    }
}

public sealed record UserAccessWrite(
    Guid AccessVersion,
    bool IsGlobalOwner,
    IReadOnlyCollection<PropertyAccessAssignment> Assignments);

public sealed record MemberAccessWrite(
    Guid AccessVersion,
    Guid? RoleId,
    IReadOnlyCollection<string> ExtraCapabilities);

public sealed record RoleCreate(string Name, IReadOnlyCollection<string> Capabilities);

public sealed record RoleWrite(Guid Version, bool IsActive, IReadOnlyCollection<string> Capabilities);

public sealed record CapabilityAccessItem(
    string Key,
    string Module,
    string Action,
    bool PropertyEligible);
