using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Models;
using BHMS_Backend.Web.Services;
using Microsoft.AspNetCore.Mvc;

namespace BHMS_Backend.Web.Endpoints;

public sealed class UserPropertyScopes : IEndpointGroup
{
    public static string? RoutePrefix => "/api/v1/users";

    public static void Map(RouteGroupBuilder groupBuilder)
    {
        groupBuilder.MapPut(Set, "{id:guid}/property-scope").RequireAuthorization();
    }

    [EndpointSummary("Set User Property scope")]
    [EndpointDescription("Replaces a user's active Property assignments. Scope changes invalidate existing bearer access.")]
    public static async Task<IResult> Set(
        Guid id,
        [FromBody] SetUserPropertyScopesRequest request,
        IUser currentUser,
        IAccessService accessService,
        CancellationToken cancellationToken)
    {
        if (currentUser.Id is not { } actorId)
        {
            return Results.Unauthorized();
        }

        var result = await accessService.SetUserPropertyScopesAsync(
            actorId, id, request.PropertyIds, cancellationToken);
        if (result.Succeeded)
        {
            return Results.NoContent();
        }

        var status = result.ErrorCode switch
        {
            AuditReasonCode.MissingCapability or AuditReasonCode.GrantBeyondActor
                or AuditReasonCode.PropertyScopeBeyondActor or AuditReasonCode.ProtectedOwner
                or AuditReasonCode.SelfAssignment => StatusCodes.Status403Forbidden,
            AuditReasonCode.TargetNotFound => StatusCodes.Status404NotFound,
            AuditReasonCode.InactiveProperty or AuditReasonCode.InvalidAssignment
                => StatusCodes.Status400BadRequest,
            _ => StatusCodes.Status409Conflict,
        };
        var code = status switch
        {
            StatusCodes.Status403Forbidden => "forbidden",
            StatusCodes.Status404NotFound => "resource_not_found",
            StatusCodes.Status400BadRequest => "validation_failed",
            _ => "conflict",
        };
        var extensions = new Dictionary<string, object?>
        {
            ["code"] = code,
            ["errors"] = result.Errors
        };

        return Results.Problem(
            statusCode: status,
            title: "Property scope could not be updated.",
            extensions: extensions);
    }
}

public sealed record SetUserPropertyScopesRequest(IReadOnlyCollection<Guid> PropertyIds);
