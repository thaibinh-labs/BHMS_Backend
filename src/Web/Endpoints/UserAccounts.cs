using AutoMapper;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Users;
using BHMS_Backend.Web.Contracts;
using BHMS_Backend.Web.Infrastructure.RateLimiting;
using Microsoft.AspNetCore.Mvc;

namespace BHMS_Backend.Web.Endpoints;

public sealed class UserAccounts : IEndpointGroup
{
    public static string? RoutePrefix => "/api/v1/users";

    public static void Map(RouteGroupBuilder group)
    {
        Configure(
            group
                .MapPost("", Create)
                .Produces<UserAccountResponse>(StatusCodes.Status201Created)
                .WithIdempotency(Capabilities.AccessUsersManage, propertyScoped: false)
        );
        Configure(
            group
                .MapGet("/{userId:guid}", Detail)
                .Produces<UserAccountResponse>(StatusCodes.Status200OK)
        );
        Configure(
            group
                .MapPut("/{userId:guid}", Update)
                .Produces<UserAccountResponse>(StatusCodes.Status200OK)
        );
        Configure(
            group
                .MapPut("/{userId:guid}/status", SetStatus)
                .Produces<UserAccountResponse>(StatusCodes.Status200OK)
        );
        Configure(
                group
                    .MapPost("/{userId:guid}/reset-password", ResetPassword)
                    .Produces<UserAccountResponse>(StatusCodes.Status200OK)
            )
            .WithRateLimit(RateLimitPolicies.CredentialChange);
    }

    private static RouteHandlerBuilder Configure(RouteHandlerBuilder endpoint)
    {
        return endpoint
            .ProducesProblem(400)
            .ProducesProblem(401)
            .ProducesProblem(403)
            .ProducesProblem(404)
            .ProducesProblem(409);
    }

    [EndpointSummary("Create user account")]
    [EndpointDescription(
        "Owner creates an active account with a stable email login, display name, initial password and "
            + "valid Owner status or Property assignments. All writes and audit commit atomically."
    )]
    public static async Task<IResult> Create(
        [FromBody] CreateUserAccountRequest request,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            mapper.Map<CreateUserAccountCommand>(request),
            cancellationToken
        );
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Created(
                $"/api/v1/users/{result.Value.Id:D}",
                mapper.Map<UserAccountResponse>(result.Value)
            );
    }

    [EndpointSummary("Get user account")]
    [EndpointDescription(
        "Owner reads a user profile, lifecycle status, assignments, revision and available historical "
            + "metadata. No credential state is returned."
    )]
    public static async Task<IResult> Detail(
        Guid userId,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(new GetUserAccountQuery(userId), cancellationToken);
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Ok(mapper.Map<UserAccountResponse>(result.Value));
    }

    [EndpointSummary("Update user profile")]
    [EndpointDescription(
        "Owner changes a user's display name using the expected access revision and business reason. "
            + "Login identifier and access assignments remain immutable in this operation."
    )]
    public static async Task<IResult> Update(
        Guid userId,
        [FromBody] UpdateUserAccountRequest request,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new UpdateUserAccountCommand(
                userId,
                request.AccessVersion,
                request.DisplayName,
                request.Reason
            ),
            cancellationToken
        );
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Ok(mapper.Map<UserAccountResponse>(result.Value));
    }

    [EndpointSummary("Set user account status")]
    [EndpointDescription(
        "Owner sets another account active or inactive using its expected revision and a business reason, "
            + "and invalidates its existing tokens. Deactivation keeps history and the last active Owner; "
            + "activation needs valid Owner status or a readable staff membership. An account already in the "
            + "requested state is returned unchanged and records no audit."
    )]
    public static async Task<IResult> SetStatus(
        Guid userId,
        [FromBody] SetUserAccountStatusRequest request,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new SetUserAccountStatusCommand(
                userId,
                request.AccessVersion,
                request.IsActive,
                request.Reason
            ),
            cancellationToken
        );
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Ok(mapper.Map<UserAccountResponse>(result.Value));
    }

    [EndpointSummary("Reset user password")]
    [EndpointDescription(
        "Owner supplies a new password for another account using its expected revision and reason. "
            + "Revokes existing tokens without reactivating an inactive account or requiring a forced password "
            + "change."
    )]
    public static async Task<IResult> ResetPassword(
        Guid userId,
        [FromBody] ResetUserPasswordRequest request,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new ResetUserPasswordCommand(
                userId,
                request.AccessVersion,
                request.NewPassword,
                request.Reason
            ),
            cancellationToken
        );
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Ok(mapper.Map<UserAccountResponse>(result.Value));
    }
}
