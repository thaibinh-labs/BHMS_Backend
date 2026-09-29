using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Exceptions;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Models;
using BHMS_Backend.Application.Common.Security;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace BHMS_Backend.Web.Endpoints;

public sealed class UserPropertyScopes : IEndpointGroup
{
    public static string? RoutePrefix => "/api/v1/users";

    public static void Map(RouteGroupBuilder groupBuilder)
    {
        groupBuilder.MapPut(Set, "/{userId:guid}/property-scope")
            .RequireAuthorization();
    }

    [EndpointSummary("Set User Property scope")]
    [EndpointDescription("Replaces the active Property assignments for a User and invalidates existing bearer access.")]
    public static async Task<Ok> Set(
        Guid userId,
        [FromBody] SetUserPropertyScopesRequest request,
        IUser currentUser,
        IAccessService accessService,
        CancellationToken cancellationToken)
    {
        var actorId = currentUser.Id ?? throw new UnauthorizedAccessException();
        if (request.PropertyIds is null)
        {
            throw new ValidationException([
                new FluentValidation.Results.ValidationFailure("propertyIds", "PropertyIds is required.")]);
        }
        var result = await accessService.SetUserPropertyScopesAsync(
            actorId, userId, request.PropertyIds, cancellationToken);
        ThrowIfFailed(result);
        return TypedResults.Ok();
    }

    private static void ThrowIfFailed(Result result)
    {
        if (result.Succeeded)
        {
            return;
        }

        if (result.ErrorCode == AuditReasonCode.TargetNotFound)
        {
            throw new NotFoundException("User", "The target account was not found.");
        }

        if (result.ErrorCode is AuditReasonCode.MissingCapability
            or AuditReasonCode.GrantBeyondActor
            or AuditReasonCode.GrantBeyondPropertyScope
            or AuditReasonCode.SelfAssignment
            or AuditReasonCode.ProtectedOwner)
        {
            throw new ForbiddenAccessException();
        }

        throw new ValidationException(result.Errors.Select(message =>
            new FluentValidation.Results.ValidationFailure("propertyIds", message)));
    }
}

public sealed record SetUserPropertyScopesRequest(IReadOnlyCollection<Guid> PropertyIds);
