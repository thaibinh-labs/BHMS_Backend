using BHMS_Backend.Application.Access.Messages;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Access;

public static class AccessInputRules
{
    public static Result Capabilities(
        IReadOnlyCollection<string>? values,
        string field = AccessFields.Capabilities
    )
    {
        if (values is null)
        {
            return Result.Failure(
                ApplicationErrors.Validation(field, AccessMessages.FieldRequired)
            );
        }
        if (values.Any(value => value is null))
        {
            return Result.Failure(
                ApplicationErrors.Validation(field, AccessMessages.CapabilityRequired)
            );
        }
        if (values.Count != values.Distinct(StringComparer.Ordinal).Count())
        {
            return Result.Failure(
                ApplicationErrors.Validation(field, AccessMessages.CapabilitiesUnique)
            );
        }

        return Result.Success();
    }

    public static Result Assignments(
        IReadOnlyCollection<PropertyAccessAssignment>? assignments,
        string field = AccessFields.Assignments
    )
    {
        if (assignments is null || assignments.Any(item => item is null))
        {
            return Result.Failure(
                ApplicationErrors.Validation(field, AccessMessages.FieldRequired)
            );
        }

        foreach (var assignment in assignments)
        {
            var grants = Capabilities(assignment.ExtraCapabilities, AccessFields.ExtraCapabilities);
            if (grants.IsFailure)
            {
                return grants;
            }
        }
        if (assignments.Count != assignments.Select(item => item.PropertyId).Distinct().Count())
        {
            return Result.Failure(
                ApplicationErrors.Validation(field, AccessMessages.AssignmentsUnique)
            );
        }

        return Result.Success();
    }
}
