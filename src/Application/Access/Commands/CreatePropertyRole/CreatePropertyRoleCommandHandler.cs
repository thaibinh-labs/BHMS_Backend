using BHMS_Backend.Application.Access.Auditing;
using BHMS_Backend.Application.Access.Messages;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;

namespace BHMS_Backend.Application.Access;

public sealed class CreatePropertyRoleCommandHandler(
    IUser user,
    IAccessStore store,
    AccessMutationRunner mutations
) : IRequestHandler<CreatePropertyRoleCommand, Result<RoleAccessDto>>
{
    public Task<Result<RoleAccessDto>> Handle(
        CreatePropertyRoleCommand request,
        CancellationToken cancellationToken
    )
    {
        if (user.Id is not { } actorId)
        {
            return Task.FromResult(
                Result<RoleAccessDto>.Failure(ApplicationErrors.Unauthenticated())
            );
        }
        var (propertyId, name, capabilities) = (
            request.PropertyId,
            request.Name,
            request.Capabilities
        );
        // Chosen once, so a retried attempt creates the same role.
        var roleId = Guid.CreateVersion7();

        return mutations.RunAsync(
            actorId,
            propertyId,
            CreatePropertyRoleCommand.Operation,
            null,
            async actor =>
            {
                if (await store.GetPropertyStatusAsync(propertyId, cancellationToken) is null)
                {
                    return Result<RoleAccessDto>.Failure(
                        AccessErrors.NotFound(ResourceNames.Property, propertyId)
                    );
                }
                if (
                    string.IsNullOrWhiteSpace(name)
                    || name.Trim().Length > AccessLimits.RoleNameMaxLength
                )
                {
                    return Result<RoleAccessDto>.Failure(
                        ApplicationErrors.Validation(
                            AccessFields.Name,
                            AccessMessages.RoleNameRequired
                        )
                    );
                }
                var capabilityCheck = AccessAssignments.ValidateRoleCapabilities(
                    capabilities,
                    actor,
                    propertyEligible: true
                );
                if (capabilityCheck.IsFailure)
                {
                    return Result<RoleAccessDto>.Failure(capabilityCheck.Error);
                }

                var created = await store.CreateRoleAsync(
                    roleId,
                    propertyId,
                    name.Trim(),
                    capabilities,
                    cancellationToken
                );
                if (created.IsFailure)
                {
                    return Result<RoleAccessDto>.Failure(created.Error);
                }
                mutations.StageSucceeded(
                    actor,
                    CreatePropertyRoleCommand.Operation,
                    roleId,
                    propertyId,
                    AccessAuditEvents.RoleCreated(capabilities)
                );

                return Result<RoleAccessDto>.Success(
                    new RoleAccessDto(
                        roleId,
                        name.Trim(),
                        propertyId,
                        true,
                        false,
                        created.Value,
                        capabilities.Order(StringComparer.Ordinal).ToArray()
                    )
                );
            },
            cancellationToken
        );
    }
}
