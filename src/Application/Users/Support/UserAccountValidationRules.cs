using BHMS_Backend.Application.Common.Messages;
using BHMS_Backend.Application.Users.Messages;
using BHMS_Backend.Domain.Common;

namespace BHMS_Backend.Application.Users;

internal static class UserAccountValidationRules
{
    internal static IRuleBuilderOptions<T, string> AccountText<T>(
        this IRuleBuilder<T, string> rule,
        string field,
        int maxLength
    )
    {
        return rule.Must(value => TextRules.IsRequired(value, maxLength))
            .WithMessage(_ => MessageText.Format(UserMessages.AccountTextRequired, maxLength))
            .OverridePropertyName(field);
    }

    internal static IRuleBuilderOptions<T, string> RequiredPassword<T>(
        this IRuleBuilder<T, string> rule,
        string field
    )
    {
        // Presence only. Identity owns password policy, and passwords are never trimmed.
        return rule.Must(value => !string.IsNullOrEmpty(value))
            .WithMessage(_ => UserMessages.PasswordRequired)
            .OverridePropertyName(field);
    }
}
