using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Exceptions;
using ValidationException = BHMS_Backend.Application.Common.Exceptions.ValidationException;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Users.Auditing;
using FluentValidation.Results;

namespace BHMS_Backend.Application.Users;

public sealed class CreateUserAccountCommandHandler(
    IUser user,
    IIdentityService identity,
    IUserAccountStore store,
    IAccessService access,
    IAuditService audit,
    TimeProvider clock,
    UserAccountMutationRunner mutations) : IRequestHandler<CreateUserAccountCommand, UserAccountDocument>
{
    public Task<UserAccountDocument> Handle(CreateUserAccountCommand request, CancellationToken cancellationToken)
    {
        var actorId = user.Id ?? throw new UnauthorizedAccessException();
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
                    clock.GetUtcNow());

                await identity.CreateInactiveUserAsync(account, request.Credentials.InitialPassword, cancellationToken);
                await access.InitializeUserAccessAsync(
                    actorId,
                    userId,
                    request.Access.IsGlobalOwner,
                    request.Access.Assignments,
                    cancellationToken);

                var target = await UserAccountDocuments.TargetAsync(
                    store,
                    userId,
                    null,
                    cancellationToken);

                await store.UpdateAsync(target with { IsActive = true }, target.AccessVersion, cancellationToken);

                if (!request.Access.IsGlobalOwner)
                {
                    var readable = await access.GetPropertyScopeAsync(userId, Capabilities.PropertyRead, cancellationToken);

                    if (!readable.PropertyIds.SetEquals(request.Access.Assignments.Select(item => item.PropertyId)))
                    {
                        throw new ValidationException([new ValidationFailure(
                            "access.assignments",
                            "Every staff assignment must provide active readable access.")]);
                    }
                }

                audit.StageSucceeded(UserAuditEvents.Succeeded(
                    actor,
                    request.AuditOperation,
                    userId,
                    request.Reason.Trim(),
                    UserAuditEvents.Created(request.Access.IsGlobalOwner, request.Access.Assignments)));

                return await UserAccountDocuments.ReadAsync(
                    store,
                    access,
                    actorId,
                    userId,
                    cancellationToken);
            },
            cancellationToken);
    }
}
