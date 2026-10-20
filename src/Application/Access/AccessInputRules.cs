using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;

namespace BHMS_Backend.Application.Access;

public static class AccessInputRules
{
    public static Result Capabilities(
        IReadOnlyCollection<string>? values,
        string field = "capabilities"
    )
    {
        if (values is null)
        {
            return Result.Failure(ApplicationErrors.Validation(field, "This field is required."));
        }
        if (values.Any(value => value is null))
        {
            return Result.Failure(
                ApplicationErrors.Validation(field, "Each capability is required.")
            );
        }
        if (values.Count != values.Distinct(StringComparer.Ordinal).Count())
        {
            return Result.Failure(
                ApplicationErrors.Validation(field, "Capabilities must be unique.")
            );
        }

        return Result.Success();
    }

    public static Result Assignments(
        IReadOnlyCollection<PropertyAccessAssignment>? assignments,
        string field = "assignments"
    )
    {
        if (assignments is null || assignments.Any(item => item is null))
        {
            return Result.Failure(ApplicationErrors.Validation(field, "This field is required."));
        }

        foreach (var assignment in assignments)
        {
            var grants = Capabilities(assignment.ExtraCapabilities, "extraCapabilities");
            if (grants.IsFailure)
            {
                return grants;
            }
        }
        if (assignments.Count != assignments.Select(item => item.PropertyId).Distinct().Count())
        {
            return Result.Failure(
                ApplicationErrors.Validation(field, "Property assignments must be unique.")
            );
        }

        return Result.Success();
    }
}
