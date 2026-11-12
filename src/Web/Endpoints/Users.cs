using AutoMapper;
using BHMS_Backend.Application.Users;
using BHMS_Backend.Infrastructure.Identity;
using BHMS_Backend.Web.Contracts;
using BHMS_Backend.Web.Infrastructure.Messages;
using Microsoft.AspNetCore.Authentication.BearerToken;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace BHMS_Backend.Web.Endpoints;

public class Users : IEndpointGroup
{
    public static string? RoutePrefix => "/api/v1/users";

    public static void Map(RouteGroupBuilder groupBuilder)
    {
        groupBuilder
            .MapPost(Login, "login")
            .AllowAnonymous()
            .RequireRateLimiting(IdentityRateLimitPolicy.Name);

        groupBuilder
            .MapPost(Refresh, "refresh")
            .AllowAnonymous()
            .RequireRateLimiting(IdentityRateLimitPolicy.RefreshName);

        groupBuilder
            .MapPost(Logout, "logout")
            .Produces(StatusCodes.Status200OK)
            .RequireAuthorization();

        groupBuilder
            .MapGet(Me, "me")
            .Produces<CurrentUserResponse>()
            .RequireAuthorization()
            .ProducesProblem(401);

        groupBuilder
            .MapPost(ChangePassword, "change-password")
            .Produces(StatusCodes.Status204NoContent)
            .RequireAuthorization()
            .RequireRateLimiting(IdentityRateLimitPolicy.Name)
            .ProducesProblem(400)
            .ProducesProblem(401)
            .ProducesProblem(409)
            .ProducesProblem(429);
    }

    [EndpointSummary("Change own password")]
    [EndpointDescription(
        "Changes the authenticated user's password after checking the current password and expected access revision. All existing access and refresh tokens become invalid; log in again."
    )]
    public static async Task<IResult> ChangePassword(
        [FromBody] ChangeOwnPasswordRequest request,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            mapper.Map<ChangeOwnPasswordCommand>(request),
            cancellationToken
        );
        return result.IsFailure ? result.Error.ToHttpResult() : TypedResults.NoContent();
    }

    [EndpointSummary("Log in")]
    [EndpointDescription(
        "Authenticates an active user and returns bearer access and refresh tokens."
    )]
    public static async Task<
        Results<Ok<AccessTokenResponse>, EmptyHttpResult, ProblemHttpResult>
    > Login([FromBody] LoginRequest login, SignInManager<ApplicationUser> signInManager)
    {
        signInManager.AuthenticationScheme = IdentityConstants.BearerScheme;

        var result = await signInManager.PasswordSignInAsync(
            login.Email,
            login.Password,
            isPersistent: false,
            lockoutOnFailure: true
        );

        if (!result.Succeeded)
        {
            return TypedResults.Problem(
                statusCode: StatusCodes.Status401Unauthorized,
                title: HttpErrorMessages.LoginFailedTitle,
                detail: HttpErrorMessages.InvalidLoginCredentials
            );
        }

        // SignInManager has already written the bearer response.
        return TypedResults.Empty;
    }

    [EndpointSummary("Refresh token")]
    [EndpointDescription("Returns new bearer tokens only while the account remains active.")]
    public static async Task<Results<SignInHttpResult, ChallengeHttpResult>> Refresh(
        [FromBody] RefreshRequest request,
        SignInManager<ApplicationUser> signInManager,
        IOptionsMonitor<BearerTokenOptions> bearerTokenOptions,
        TimeProvider timeProvider
    )
    {
        var refreshTokenProtector = bearerTokenOptions
            .Get(IdentityConstants.BearerScheme)
            .RefreshTokenProtector;
        var refreshTicket = refreshTokenProtector.Unprotect(request.RefreshToken);

        if (
            refreshTicket?.Properties?.ExpiresUtc is not { } expiresUtc
            || timeProvider.GetUtcNow() >= expiresUtc
            || await signInManager.ValidateSecurityStampAsync(refreshTicket.Principal)
                is not { IsActive: true } user
        )
        {
            return TypedResults.Challenge();
        }

        var newPrincipal = await signInManager.CreateUserPrincipalAsync(user);
        return TypedResults.SignIn(
            newPrincipal,
            authenticationScheme: IdentityConstants.BearerScheme
        );
    }

    [EndpointSummary("Current user")]
    [EndpointDescription(
        "Returns the authenticated active user's server-derived identity and effective access."
    )]
    public static async Task<IResult> Me(ISender sender, CancellationToken cancellationToken)
    {
        var result = await sender.Send(new GetCurrentUserQuery(), cancellationToken);
        if (result.IsFailure)
        {
            return result.Error.ToHttpResult();
        }

        var user = result.Value;
        return TypedResults.Ok(
            new CurrentUserResponse(
                user.Id,
                user.DisplayName,
                user.IsActive,
                user.HasGlobalPropertyAccess,
                user.GlobalCapabilities,
                user.AccessVersion
            )
        );
    }

    [EndpointSummary("Log out")]
    [EndpointDescription(
        "Ends all of the authenticated user's sessions on every device. Takes no body; an empty JSON object is still accepted. Existing access and refresh tokens become invalid; the client must also discard its tokens."
    )]
    public static async Task<IResult> Logout(ISender sender, CancellationToken cancellationToken)
    {
        var result = await sender.Send(new LogoutCommand(), cancellationToken);
        return result.IsFailure ? result.Error.ToHttpResult() : TypedResults.Ok();
    }
}
