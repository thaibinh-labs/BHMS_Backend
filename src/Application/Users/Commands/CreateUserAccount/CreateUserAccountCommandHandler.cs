using BHMS_Backend.Application.Access;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Users.Auditing;
using BHMS_Backend.Application.Users.Messages;

namespace BHMS_Backend.Application.Users;

public sealed class CreateUserAccountCommandHandler(
    IIdentityService identity,
    IUserAccountStore store,
    IAccessStore accessStore,
    IAccessReader access,
    AccessOnboarding onboardingAccess,
    IAuditScope audit,
    TimeProvider clock,
    ICurrentAccess currentAccess
) : IRequestHandler<CreateUserAccountCommand, Result<UserAccountDto>>
{
    public async Task<Result<UserAccountDto>> Handle(
        CreateUserAccountCommand request,
        CancellationToken cancellationToken
    )
    {
        var userId = Guid.CreateVersion7();

        var account = new NewIdentityAccount(
            userId,
            request.Profile.LoginIdentifier.Trim(),
            request.Profile.DisplayName.Trim(),
            currentAccess.UserId,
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
            currentAccess.UserId,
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

        audit.Resource(userId);
        audit.Workflow($"user-onboarding:{userId:D}");
        audit.Change([
            UserAuditDefinitions.IsActive.Change(null, true),
            UserAuditDefinitions.IsGlobalOwner.Change(null, request.Access.IsGlobalOwner),
            UserAuditDefinitions.Profile.Change(null, UserAuditMarkers.Created),
            UserAuditDefinitions.Assignments.Change(null, request.Access.Assignments),
        ]);

        return await UserAccountDocuments.ReadAsync(store, accessStore, userId, cancellationToken);
    }
}
