using BHMS_Backend.Application.Access.Messages;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Access;

/// <summary>The membership rules shared by every access change.</summary>
public sealed class AccessAssignments(IAccessStore store)
{
    /// <summary>Checks an assignment and, when it is allowed, writes the membership.</summary>
    public async Task<Result> ApplyAsync(
        Guid actorId,
        Guid userId,
        PropertyAccessAssignment assignment,
        CancellationToken cancellationToken
    )
    {
        var existing = await store.GetMembershipAsync(
            userId,
            assignment.PropertyId,
            cancellationToken
        );
        var status = await store.GetPropertyStatusAsync(assignment.PropertyId, cancellationToken);
        if (status is null)
        {
            return Result.Failure(
                AccessErrors.NotFound(ResourceNames.Property, assignment.PropertyId)
            );
        }
        if (existing is not { IsActive: true } && status != PropertyStatus.Active)
        {
            return Invalid(
                AccessFields.PropertyId,
                AccessMessages.AssignedPropertyActive,
                AuditReasonCode.InvalidAssignment
            );
        }

        await store.LockRolesAsync([assignment.RoleId], false, cancellationToken);
        var role = await store.GetRoleAsync(
            assignment.RoleId,
            assignment.PropertyId,
            cancellationToken
        );
        if (role is null)
        {
            return Result.Failure(AccessErrors.NotFound(ResourceNames.Role, assignment.RoleId));
        }
        if (!role.IsAssignableAt)
        {
            return Invalid(
                AccessFields.RoleId,
                AccessMessages.AssignableRoleRequired,
                AuditReasonCode.InvalidAssignment
            );
        }
        await store.UpsertMembershipAsync(
            actorId,
            userId,
            assignment.PropertyId,
            role.Id,
            cancellationToken
        );
        return Result.Success();
    }

    private static Result Invalid(string field, string message, string reason) =>
        Result.Failure(ApplicationErrors.Validation(field, message, reason));
}
