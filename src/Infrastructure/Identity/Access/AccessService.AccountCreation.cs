using BHMS_Backend.Application.Access;
using BHMS_Backend.Application.Access.Messages;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Users;
using BHMS_Backend.Domain.Constants;
using BHMS_Backend.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace BHMS_Backend.Infrastructure.Identity;

public sealed partial class AccessService
{
    public async Task<Result> InitializeUserAccessAsync(
        Guid actorId,
        Guid userId,
        bool isOwner,
        IReadOnlyCollection<PropertyAccessAssignment> assignments,
        CancellationToken cancellationToken = default
    )
    {
        if (context.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException(
                "Account onboarding requires an existing transaction."
            );
        }

        var actorResult = await RequireManagementAsync(
            actorId,
            null,
            Capabilities.AccessUsersManage,
            cancellationToken
        );

        if (actorResult.IsFailure)
        {
            return Result.Failure(actorResult.Error);
        }

        var shape = AccessInputRules.Assignments(
            assignments,
            UserAccountFields.Create.AccessAssignments
        );
        if (shape.IsFailure)
        {
            return shape;
        }
        var actor = actorResult.Value;

        if (actorId == userId)
        {
            return Result.Failure(AccessErrors.Forbidden(AuditReasonCode.SelfAssignment));
        }

        if (
            await context.UserRoles.AnyAsync(row => row.UserId == userId, cancellationToken)
            || await context.UserPropertyScopes.AnyAsync(
                row => row.UserId == userId,
                cancellationToken
            )
        )
        {
            return Result.Failure(
                ApplicationErrors.Validation(
                    UserAccountFields.Access,
                    AccessMessages.OnboardingAssignmentsEmpty,
                    AuditReasonCode.InvalidAssignment
                )
            );
        }

        if (isOwner ? assignments.Count != 0 : assignments.Count == 0)
        {
            return Result.Failure(
                ApplicationErrors.Validation(
                    UserAccountFields.Create.AccessAssignments,
                    AccessMessages.OnboardingScopeRequired,
                    AuditReasonCode.InvalidAssignment
                )
            );
        }

        if (isOwner)
        {
            var role = await context.Roles.SingleAsync(
                row =>
                    row.IsDefault
                    && row.IsProtected
                    && row.PropertyId == null
                    && row.Name == Roles.Owner,
                cancellationToken
            );

            await context.LockAsync<ApplicationRole>([role.Id], false, cancellationToken);

            context.UserRoles.Add(
                new ApplicationUserRole
                {
                    UserId = userId,
                    RoleId = role.Id,
                    IsActive = true,
                }
            );
        }
        else
        {
            foreach (var assignment in assignments.OrderBy(item => item.PropertyId))
            {
                var assignmentResult = await ApplyAssignmentAsync(
                    actorId,
                    userId,
                    assignment,
                    actor,
                    cancellationToken
                );
                if (assignmentResult.IsFailure)
                {
                    return Result.Failure(assignmentResult.Error);
                }
            }
        }

        await context.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
