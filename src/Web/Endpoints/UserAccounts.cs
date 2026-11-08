using AutoMapper;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Users;
using BHMS_Backend.Web.Contracts;
using BHMS_Backend.Web.Infrastructure;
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
                .MapPost("/{userId:guid}/deactivate", Deactivate)
                .Produces<UserAccountResponse>(StatusCodes.Status200OK)
        );
        Configure(
            group
                .MapPost("/{userId:guid}/reactivate", Reactivate)
                .Produces<UserAccountResponse>(StatusCodes.Status200OK)
        );
        Configure(
                group
                    .MapPost("/{userId:guid}/reset-password", ResetPassword)
                    .Produces<UserAccountResponse>(StatusCodes.Status200OK)
            )
            .RequireRateLimiting(IdentityRateLimitPolicy.Name)
            .ProducesProblem(429);
    }

    private static RouteHandlerBuilder Configure(RouteHandlerBuilder endpoint)
    {
        return endpoint
            .RequireAuthorization()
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

    [EndpointSummary("Deactivate user account")]
    [EndpointDescription(
        "Owner deactivates another account using its expected revision and reason. Preserves history and "
            + "the last active Owner, and invalidates existing tokens."
    )]
    public static async Task<IResult> Deactivate(
        Guid userId,
        [FromBody] SetUserAccountStatusRequest request,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new SetUserAccountStatusCommand(userId, request.AccessVersion, false, request.Reason),
            cancellationToken
        );
        return result.IsFailure
            ? result.Error.ToHttpResult()
            : TypedResults.Ok(mapper.Map<UserAccountResponse>(result.Value));
    }

    [EndpointSummary("Reactivate user account")]
    [EndpointDescription(
        "Owner reactivates another account only with valid Owner status or a readable staff membership. "
            + "Requires the expected revision and business reason."
    )]
    public static async Task<IResult> Reactivate(
        Guid userId,
        [FromBody] SetUserAccountStatusRequest request,
        ISender sender,
        IMapper mapper,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new SetUserAccountStatusCommand(userId, request.AccessVersion, true, request.Reason),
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
