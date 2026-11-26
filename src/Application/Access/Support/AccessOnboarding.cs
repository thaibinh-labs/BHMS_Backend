using BHMS_Backend.Application.Access.Messages;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Users;

namespace BHMS_Backend.Application.Access;

/// <summary>Gives a new account its first access, inside the account-creation transaction.</summary>
public sealed class AccessOnboarding(
    IAccessStore store,
    AccessAssignments assignments,
    AccessMutationRunner mutations
)
{
    public async Task<Result> InitializeAsync(
        Guid actorId,
        Guid userId,
        bool isOwner,
        IReadOnlyCollection<PropertyAccessAssignment> requested,
        CancellationToken cancellationToken
    )
    {
        store.RequireTransaction();

        var actorResult = await mutations.RequireManagementAsync(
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
            requested,
            UserAccountFields.Create.AccessAssignments
        );
        if (shape.IsFailure)
        {
            return shape;
        }
        if (actorId == userId)
        {
            return Result.Failure(AccessErrors.Forbidden(AuditReasonCode.SelfAssignment));
        }
        if (await store.HasAnyAccessAsync(userId, cancellationToken))
        {
            return Result.Failure(
                ApplicationErrors.Validation(
                    UserAccountFields.Access,
                    AccessMessages.OnboardingAssignmentsEmpty,
                    AuditReasonCode.InvalidAssignment
                )
            );
        }
        if (isOwner ? requested.Count != 0 : requested.Count == 0)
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
            await store.SetGlobalOwnerAsync(userId, true, cancellationToken);
        }
        else
        {
            foreach (var assignment in requested.OrderBy(item => item.PropertyId))
            {
                var applied = await assignments.ApplyAsync(
                    actorId,
                    userId,
                    assignment,
                    actorResult.Value,
                    cancellationToken
                );
                if (applied.IsFailure)
                {
                    return applied;
                }
            }
        }
        await store.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
