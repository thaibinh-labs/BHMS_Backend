namespace BHMS_Backend.Application.Users;

internal static class UserAccountValidationRules
{
    internal static IRuleBuilderOptions<T, string> AccountText<T>(
        this IRuleBuilder<T, string> rule,
        string field,
        int maxLength
    )
    {
        return rule.Must(value =>
                !string.IsNullOrWhiteSpace(value)
                && value.Trim().Length <= maxLength
                && !value.Any(char.IsControl)
            )
            .WithMessage(
                $"A value of at most {maxLength} characters without control characters is required."
            )
            .OverridePropertyName(field);
    }

    internal static IRuleBuilderOptions<T, string> RequiredPassword<T>(
        this IRuleBuilder<T, string> rule,
        string field
    )
    {
        // Presence only. Identity owns password policy, and passwords are never trimmed.
        return rule.Must(value => !string.IsNullOrEmpty(value))
            .WithMessage("A password is required.")
            .OverridePropertyName(field);
    }
}
