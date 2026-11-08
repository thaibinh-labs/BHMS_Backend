using AutoMapper;
using BHMS_Backend.Application.Access;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Pagination;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Infrastructure.Identity;
using BHMS_Backend.Web.Contracts;
using BHMS_Backend.Web.Infrastructure;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace BHMS_Backend.Web.Endpoints;

public sealed class AccessAdministration : IEndpointGroup
{
    public static string? RoutePrefix => "/api/v1";

    public static void Map(RouteGroupBuilder group)
    {
        Configure(
            group
                .MapGet("/users", Users)
                .Produces<PageResponse<AccessUserSummaryResponse>>(StatusCodes.Status200OK)
        );
        Configure(
            group
                .MapGet("/users/{userId:guid}/access", UserAccess)
                .Produces<UserAccessResponse>(StatusCodes.Status200OK)
        );
        Configure(
            group
                .MapPut("/users/{userId:guid}/access", SetUserAccess)
                .Produces<UserAccessResponse>(StatusCodes.Status200OK)
        );
        Configure(
            group.MapGet("/roles", Roles).Produces<RoleAccessResponse[]>(StatusCodes.Status200OK)
        );
        Configure(
            group
                .MapPut("/roles/{roleId:guid}", SetGlobalRole)
                .Produces<RoleAccessResponse>(StatusCodes.Status200OK)
        );
        Configure(
            group
                .MapGet("/access/capabilities", Capabilities)
                .Produces<CapabilityResponse[]>(StatusCodes.Status200OK)
        );
        Configure(
            group
                .MapGet("/properties/{propertyId:guid}/access", CurrentPropertyAccess)
                .Produces<PropertyAccessResponse>(StatusCodes.Status200OK)
        );
        Configure(
            group
                .MapGet("/properties/{propertyId:guid}/users", Members)
                .Produces<PageResponse<AccessUserSummaryResponse>>(StatusCodes.Status200OK)
        );
        Configure(
            group
                .MapGet("/properties/{propertyId:guid}/users/{userId:guid}/access", MemberAccess)
                .Produces<MemberAccessResponse>(StatusCodes.Status200OK)
        );
        Configure(
            group
                .MapPut("/properties/{propertyId:guid}/users/{userId:guid}/access", SetMemberAccess)
                .Produces<MemberAccessResponse>(StatusCodes.Status200OK)
        );
        Configure(
            group
                .MapGet("/properties/{propertyId:guid}/roles", PropertyRoles)
                .Produces<RoleAccessResponse[]>(StatusCodes.Status200OK)
        );
        Configure(
            group
                .MapPost("/properties/{propertyId:guid}/roles", CreatePropertyRole)
                .Produces<RoleAccessResponse>(StatusCodes.Status200OK)
                .WithIdempotency(
                    Application.Common.Security.Capabilities.AccessRolesManage,
                    propertyScoped: true
                )
        );
        Configure(
            group
                .MapPut("/properties/{propertyId:guid}/roles/{roleId:guid}", SetPropertyRole)
                .Produces<RoleAccessResponse>(StatusCodes.Status200OK)
        );
    }

    private static void Configure(RouteHandlerBuilder endpoint)
    {
        endpoint
            .RequireAuthorization()
            .ProducesProblem(400)
            .ProducesProblem(401)
            .ProducesProblem(403)
            .ProducesProblem(404)
            .ProducesProblem(409);
    }

    private static Guid Actor(IUser user) => user.Id ?? throw new UnauthorizedAccessException();

    [EndpointSummary("List users")]
    [EndpointDescription(
        "Searches and paginates user accounts available to global access administrators."
    )]
    public static async Task<IResult> Users(
        IUser user,
        IAccessService access,
        IMapper mapper,
        CancellationToken cancellationToken,
        [FromQuery] string? search = null,
        [FromQuery] int page = PaginationDefaults.Page,
        [FromQuery] int pageSize = PaginationDefaults.PageSize
    )
    {
        var result = await access.GetUsersAsync(
            Actor(user),
            null,
            search,
            page,
            pageSize,
            cancellationToken
        );
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Ok(mapper.Map<PageResponse<AccessUserSummaryResponse>>(result.Value));
    }

    [EndpointSummary("List Property members")]
    [EndpointDescription(
        "Searches and paginates users with an active membership in the specified Property. Results are scoped before counting and paging."
    )]
    public static async Task<IResult> Members(
        Guid propertyId,
        IUser user,
        IAccessService access,
        IMapper mapper,
        CancellationToken cancellationToken,
        [FromQuery] string? search = null,
        [FromQuery] int page = PaginationDefaults.Page,
        [FromQuery] int pageSize = PaginationDefaults.PageSize
    )
    {
        var result = await access.GetUsersAsync(
            Actor(user),
            propertyId,
            search,
            page,
            pageSize,
            cancellationToken
        );
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Ok(mapper.Map<PageResponse<AccessUserSummaryResponse>>(result.Value));
    }

    [EndpointSummary("Get user access")]
    [EndpointDescription(
        "Returns the user's global Owner status and complete set of Property role and extra-capability assignments."
    )]
    public static async Task<IResult> UserAccess(
        Guid userId,
        IUser user,
        IAccessService access,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        var result = await access.GetUserAccessAsync(Actor(user), userId, cancellationToken);
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Ok(mapper.Map<UserAccessResponse>(result.Value));
    }

    [EndpointSummary("Replace user access")]
    [EndpointDescription(
        "Replaces the user's global Owner status and complete set of Property assignments using the expected access version."
    )]
    public static async Task<IResult> SetUserAccess(
        Guid userId,
        [FromBody] ReplaceUserAccessRequest request,
        IUser user,
        IAccessService access,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        var assignments = request.Assignments is null
            ? null!
            : mapper.Map<PropertyAccessAssignment[]>(request.Assignments);
        var result = await access.SetUserAccessAsync(
            Actor(user),
            userId,
            request.AccessVersion,
            request.IsGlobalOwner,
            assignments,
            cancellationToken
        );
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Ok(mapper.Map<UserAccessResponse>(result.Value));
    }

    [EndpointSummary("Get current Property access")]
    [EndpointDescription(
        "Returns the authenticated user's role capabilities, extra capabilities, effective capabilities, and access version in the specified Property."
    )]
    public static async Task<IResult> CurrentPropertyAccess(
        Guid propertyId,
        IUser user,
        IAccessService access,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        var result = await access.GetPropertyAccessAsync(
            Actor(user),
            propertyId,
            cancellationToken
        );
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Ok(mapper.Map<PropertyAccessResponse>(result.Value));
    }

    [EndpointSummary("Get member access")]
    [EndpointDescription(
        "Returns a user's assigned role and effective capabilities in the specified Property."
    )]
    public static async Task<IResult> MemberAccess(
        Guid propertyId,
        Guid userId,
        IUser user,
        IAccessService access,
        IMapper mapper,
        UserManager<ApplicationUser> users,
        CancellationToken cancellationToken
    )
    {
        var result = await access.GetMemberAccessAsync(
            Actor(user),
            propertyId,
            userId,
            cancellationToken
        );
        return await MemberResponseAsync(result, userId, users, mapper);
    }

    [EndpointSummary("Replace member access")]
    [EndpointDescription(
        "Replaces a user's role and extra capabilities in the specified Property using the expected access version. A null role removes the membership."
    )]
    public static async Task<IResult> SetMemberAccess(
        Guid propertyId,
        Guid userId,
        [FromBody] ReplaceMemberAccessRequest request,
        IUser user,
        IAccessService access,
        IMapper mapper,
        UserManager<ApplicationUser> users,
        CancellationToken cancellationToken
    )
    {
        var result = await access.SetMemberAccessAsync(
            Actor(user),
            propertyId,
            userId,
            request.AccessVersion,
            request.RoleId,
            request.ExtraCapabilities,
            cancellationToken
        );
        return await MemberResponseAsync(result, userId, users, mapper);
    }

    [EndpointSummary("List shared roles")]
    [EndpointDescription("Returns shared default roles available for global administration.")]
    public static async Task<IResult> Roles(
        IUser user,
        IAccessService access,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        var result = await access.GetRolesAsync(Actor(user), null, cancellationToken);
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Ok(mapper.Map<RoleAccessResponse[]>(result.Value));
    }

    [EndpointSummary("List Property roles")]
    [EndpointDescription(
        "Returns the shared operational defaults and Property-local roles available in the specified Property."
    )]
    public static async Task<IResult> PropertyRoles(
        Guid propertyId,
        IUser user,
        IAccessService access,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        var result = await access.GetRolesAsync(Actor(user), propertyId, cancellationToken);
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Ok(mapper.Map<RoleAccessResponse[]>(result.Value));
    }

    [EndpointSummary("Create Property role")]
    [EndpointDescription(
        "Creates a role owned by the specified Property with the provided capability set."
    )]
    public static async Task<IResult> CreatePropertyRole(
        Guid propertyId,
        [FromBody] CreatePropertyRoleRequest request,
        IUser user,
        IAccessService access,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        var result = await access.CreatePropertyRoleAsync(
            Actor(user),
            propertyId,
            request.Name,
            request.Capabilities,
            cancellationToken
        );
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Ok(mapper.Map<RoleAccessResponse>(result.Value));
    }

    [EndpointSummary("Update shared role")]
    [EndpointDescription(
        "Updates the active state and capabilities of a shared default role using its expected version."
    )]
    public static async Task<IResult> SetGlobalRole(
        Guid roleId,
        [FromBody] UpdateRoleRequest request,
        IUser user,
        IAccessService access,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        var result = await access.UpdateScopedRoleAsync(
            Actor(user),
            null,
            roleId,
            request.Version,
            request.Capabilities,
            request.IsActive,
            cancellationToken
        );
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Ok(mapper.Map<RoleAccessResponse>(result.Value));
    }

    [EndpointSummary("Update Property role")]
    [EndpointDescription(
        "Updates the active state and capabilities of a role owned by the specified Property using its expected version."
    )]
    public static async Task<IResult> SetPropertyRole(
        Guid propertyId,
        Guid roleId,
        [FromBody] UpdateRoleRequest request,
        IUser user,
        IAccessService access,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        var result = await access.UpdateScopedRoleAsync(
            Actor(user),
            propertyId,
            roleId,
            request.Version,
            request.Capabilities,
            request.IsActive,
            cancellationToken
        );
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Ok(mapper.Map<RoleAccessResponse>(result.Value));
    }

    [EndpointSummary("List capabilities")]
    [EndpointDescription(
        "Returns the capability catalog, including whether each capability can be assigned to Property roles and grants."
    )]
    public static async Task<IResult> Capabilities(
        IUser user,
        IAccessService access,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        var authorization = await access.GetRolesAsync(Actor(user), null, cancellationToken);
        return authorization.IsFailure
            ? authorization.Error.ToHttpResult()
            : TypedResults.Ok(mapper.Map<CapabilityResponse[]>(CapabilityCatalog.All));
    }

    private static async Task<IResult> MemberResponseAsync(
        Result<PropertyAccess> result,
        Guid userId,
        UserManager<ApplicationUser> users,
        IMapper mapper
    )
    {
        if (result.IsFailure)
        {
            return result.Error.ToHttpResult();
        }

        var access = mapper.Map<PropertyAccessResponse>(result.Value);
        var member = await users.FindByIdAsync(userId.ToString());
        var displayName =
            member?.DisplayName ?? member?.UserName ?? member?.Email ?? userId.ToString();

        return TypedResults.Ok(
            new MemberAccessResponse(
                access.PropertyId,
                access.RoleId,
                access.RoleName,
                access.RoleCapabilities,
                access.ExtraCapabilities,
                access.EffectiveCapabilities,
                access.AccessVersion,
                access.HasGlobalAccess,
                displayName
            )
        );
    }
}
