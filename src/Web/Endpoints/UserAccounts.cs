using BHMS_Backend.Application.Users;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace BHMS_Backend.Web.Endpoints;

public sealed class UserAccounts : IEndpointGroup
{
    public static string? RoutePrefix => "/api/v1/users";

    public static void Map(RouteGroupBuilder group)
    {
        Configure(group.MapPost("", Create));
        Configure(group.MapGet("/{userId:guid}", Detail));
        Configure(group.MapPut("/{userId:guid}", Update));
        Configure(group.MapPost("/{userId:guid}/deactivate", Deactivate));
        Configure(group.MapPost("/{userId:guid}/reactivate", Reactivate));
        Configure(group.MapPost("/{userId:guid}/reset-password", ResetPassword))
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
        "Owner creates an active account with a stable email login, display name, initial password and " +
        "valid Owner status or Property assignments. All writes and audit commit atomically.")]
    public static async Task<Created<UserAccountDocument>> Create(
        [FromBody] CreateUserAccountCommand request,
        ISender sender,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(request, cancellationToken);
        return TypedResults.Created($"/api/v1/users/{result.Id:D}", result);
    }

    [EndpointSummary("Get user account")]
    [EndpointDescription(
        "Owner reads a user profile, lifecycle status, assignments, revision and available historical " +
        "metadata. No credential state is returned.")]
    public static Task<UserAccountDocument> Detail(
        Guid userId,
        ISender sender,
        CancellationToken cancellationToken)
    {
        return sender.Send(new GetUserAccountQuery(userId), cancellationToken);
    }

    [EndpointSummary("Update user profile")]
    [EndpointDescription(
        "Owner changes a user's display name using the expected access revision and business reason. " +
        "Login identifier and access assignments remain immutable in this operation.")]
    public static Task<UserAccountDocument> Update(
        Guid userId,
        [FromBody] UpdateUserProfileRequest request,
        ISender sender,
        CancellationToken cancellationToken)
    {
        return sender.Send(
            new UpdateUserAccountCommand(
                userId,
                request.AccessVersion,
                request.DisplayName,
                request.Reason),
            cancellationToken);
    }

    [EndpointSummary("Deactivate user account")]
    [EndpointDescription(
        "Owner deactivates another account using its expected revision and reason. Preserves history and " +
        "the last active Owner, and invalidates existing tokens.")]
    public static Task<UserAccountDocument> Deactivate(
        Guid userId,
        [FromBody] UserStatusRequest request,
        ISender sender,
        CancellationToken cancellationToken)
    {
        return sender.Send(
            new SetUserAccountStatusCommand(
                userId,
                request.AccessVersion,
                false,
                request.Reason),
            cancellationToken);
    }

    [EndpointSummary("Reactivate user account")]
    [EndpointDescription(
        "Owner reactivates another account only with valid Owner status or a readable staff membership. " +
        "Requires the expected revision and business reason.")]
    public static Task<UserAccountDocument> Reactivate(
        Guid userId,
        [FromBody] UserStatusRequest request,
        ISender sender,
        CancellationToken cancellationToken)
    {
        return sender.Send(
            new SetUserAccountStatusCommand(
                userId,
                request.AccessVersion,
                true,
                request.Reason),
            cancellationToken);
    }

    [EndpointSummary("Reset user password")]
    [EndpointDescription(
        "Owner supplies a new password for another account using its expected revision and reason. " +
        "Revokes existing tokens without reactivating an inactive account or requiring a forced password " +
        "change.")]
    public static Task<UserAccountDocument> ResetPassword(
        Guid userId,
        [FromBody] ResetUserPasswordRequest request,
        ISender sender,
        CancellationToken cancellationToken)
    {
        return sender.Send(
            new ResetUserPasswordCommand(
                userId,
                request.AccessVersion,
                request.NewPassword,
                request.Reason),
            cancellationToken);
    }
}

public sealed record UpdateUserProfileRequest(
    Guid AccessVersion,
    string DisplayName,
    string Reason);

public sealed record UserStatusRequest(
    Guid AccessVersion,
    string Reason);

public sealed record ResetUserPasswordRequest(
    Guid AccessVersion,
    string NewPassword,
    string Reason);
