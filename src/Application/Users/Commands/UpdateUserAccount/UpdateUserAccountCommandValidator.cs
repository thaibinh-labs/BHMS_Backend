using BHMS_Backend.Application.Common.Validation;

namespace BHMS_Backend.Application.Users;

public sealed class UpdateUserAccountCommandValidator : AbstractValidator<UpdateUserAccountCommand>
{
    public UpdateUserAccountCommandValidator()
    {
        RuleFor(command => command.DisplayName)
            .AccountText(UserAccountFields.DisplayName, UserAccountLimits.DisplayNameMaxLength);
        RuleFor(command => command.Reason)
            .AccountText(UserAccountFields.Reason, BusinessReasonRules.MaxLength);
    }
}
