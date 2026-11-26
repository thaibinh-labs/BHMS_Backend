using BHMS_Backend.Application.Access.Messages;
using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Access;

/// <summary>The membership and capability rules shared by every access change.</summary>
public sealed class AccessAssignments(IAccessStore store, IAccessReader reader)
{
    /// <summary>Checks an assignment and, when it is allowed, writes the membership and grants.</summary>
    public async Task<Result> ApplyAsync(
        Guid actorId,
        Guid userId,
        PropertyAccessAssignment assignment,
        AuditActorSnapshot actor,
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
        if (!assignment.ExtraCapabilities.All(CapabilityCatalog.IsKnown))
        {
            return Invalid(
                AccessFields.ExtraCapabilities,
                AccessMessages.EligibleGrantRequired,
                AuditReasonCode.UnknownCapability
            );
        }
        if (!assignment.ExtraCapabilities.All(CapabilityCatalog.IsPropertyEligible))
        {
            return Invalid(
                AccessFields.ExtraCapabilities,
                AccessMessages.EligibleGrantRequired,
                AuditReasonCode.ProtectedOwner
            );
        }

        var roleCapabilities = await store.GetRoleCapabilitiesAsync(role.Id, cancellationToken);
        if (!roleCapabilities.All(CapabilityCatalog.IsPropertyEligible))
        {
            return Invalid(
                AccessFields.RoleId,
                AccessMessages.OperationalOwnerCapabilities,
                AuditReasonCode.ProtectedOwner
            );
        }

        var effective = roleCapabilities
            .Union(assignment.ExtraCapabilities, StringComparer.Ordinal)
            .ToHashSet(StringComparer.Ordinal);
        if (!effective.Contains(Capabilities.PropertyRead))
        {
            return Invalid(
                AccessFields.RoleId,
                AccessMessages.MembershipReadRequired,
                AuditReasonCode.InvalidAssignment
            );
        }
        if (
            !await reader.HasGlobalPropertyAccessAsync(actorId, cancellationToken)
            && effective.Any(capability => !actor.Capabilities.Contains(capability))
        )
        {
            return Result.Failure(AccessErrors.Forbidden(AuditReasonCode.GrantBeyondActor));
        }

        await store.UpsertMembershipAsync(
            actorId,
            userId,
            assignment.PropertyId,
            role.Id,
            cancellationToken
        );
        await store.ReplaceGrantsAsync(
            actorId,
            userId,
            assignment.PropertyId,
            assignment.ExtraCapabilities,
            cancellationToken
        );
        return Result.Success();
    }

    /// <summary>The capabilities a role may hold, and that the actor may hand out.</summary>
    public static Result ValidateRoleCapabilities(
        IReadOnlyCollection<string> capabilities,
        AuditActorSnapshot actor,
        bool propertyEligible
    )
    {
        var shape = AccessInputRules.Capabilities(capabilities);
        if (shape.IsFailure)
        {
            return shape;
        }
        if (!capabilities.All(CapabilityCatalog.IsKnown))
        {
            return Invalid(
                AccessFields.Capabilities,
                AccessMessages.KnownCapabilityRequired,
                AuditReasonCode.UnknownCapability
            );
        }
        if (propertyEligible && !capabilities.All(CapabilityCatalog.IsPropertyEligible))
        {
            return Invalid(
                AccessFields.Capabilities,
                AccessMessages.OperationalOwnerCapabilities,
                AuditReasonCode.ProtectedOwner
            );
        }
        return capabilities.All(actor.Capabilities.Contains)
            ? Result.Success()
            : Result.Failure(AccessErrors.Forbidden(AuditReasonCode.GrantBeyondActor));
    }

    private static Result Invalid(string field, string message, string reason) =>
        Result.Failure(ApplicationErrors.Validation(field, message, reason));
}
