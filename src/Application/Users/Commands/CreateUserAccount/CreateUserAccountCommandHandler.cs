using BHMS_Backend.Application.Access;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Users.Auditing;
using BHMS_Backend.Application.Users.Messages;

namespace BHMS_Backend.Application.Users;

public sealed class CreateUserAccountCommandHandler(
    IUser user,
    IIdentityService identity,
    IUserAccountStore store,
    IAccessStore accessStore,
    IAccessReader access,
    AccessOnboarding onboardingAccess,
    IAuditService audit,
    TimeProvider clock,
    UserAccountMutationRunner mutations
) : IRequestHandler<CreateUserAccountCommand, Result<UserAccountDto>>
{
    public Task<Result<UserAccountDto>> Handle(
        CreateUserAccountCommand request,
        CancellationToken cancellationToken
    )
    {
        if (user.Id is not { } actorId)
        {
            return Task.FromResult(
                Result<UserAccountDto>.Failure(ApplicationErrors.Unauthenticated())
            );
        }
        // Keep the same identity and workflow reference if the entire transaction is retried.
        var userId = Guid.CreateVersion7();

        return mutations.RunAsync(
            actorId,
            userId,
            request.AuditOperation,
            false,
            async actor =>
            {
                var account = new NewIdentityAccount(
                    userId,
                    request.Profile.LoginIdentifier.Trim(),
                    request.Profile.DisplayName.Trim(),
                    actorId,
                    clock.GetUtcNow()
                );

                var identityCreation = await identity.CreateInactiveUserAsync(
                    account,
                    request.Credentials.InitialPassword,
                    cancellationToken
                );
                if (identityCreation.IsFailure)
                {
                    return Result<UserAccountDto>.Failure(identityCreation.Error);
                }

                var onboarding = await onboardingAccess.InitializeAsync(
                    actorId,
                    userId,
                    request.Access.IsGlobalOwner,
                    request.Access.Assignments,
                    cancellationToken
                );
                if (onboarding.IsFailure)
                {
                    return Result<UserAccountDto>.Failure(onboarding.Error);
                }

                var targetResult = await UserAccountDocuments.TargetAsync(
                    store,
                    userId,
                    null,
                    cancellationToken
                );
                if (targetResult.IsFailure)
                {
                    return Result<UserAccountDto>.Failure(targetResult.Error);
                }

                var target = targetResult.Value;

                var activation = await store.UpdateAsync(
                    target with
                    {
                        IsActive = true,
                    },
                    target.AccessVersion,
                    cancellationToken
                );
                if (activation.IsFailure)
                {
                    return Result<UserAccountDto>.Failure(activation.Error);
                }

                if (!request.Access.IsGlobalOwner)
                {
                    var readable = await access.GetPropertyScopeAsync(
                        userId,
                        Capabilities.PropertyRead,
                        cancellationToken
                    );

                    if (
                        !readable.PropertyIds.SetEquals(
                            request.Access.Assignments.Select(item => item.PropertyId)
                        )
                    )
                    {
                        return Result<UserAccountDto>.Failure(
                            ApplicationErrors.Validation(
                                new Dictionary<string, string[]>
                                {
                                    [UserAccountFields.Create.AccessAssignments] =
                                    [
                                        UserMessages.StaffAssignmentsReadable,
                                    ],
                                },
                                AuditReasonCode.InvalidAssignment
                            )
                        );
                    }
                }

                audit.StageSucceeded(
                    UserAuditEvents.Succeeded(
                        actor,
                        request.AuditOperation,
                        userId,
                        request.Reason.Trim(),
                        UserAuditEvents.Created(
                            request.Access.IsGlobalOwner,
                            request.Access.Assignments
                        )
                    )
                );

                return await UserAccountDocuments.ReadAsync(
                    store,
                    accessStore,
                    userId,
                    cancellationToken
                );
            },
            cancellationToken
        );
    }
}
