using BHMS_Backend.Application.Common.Validation;

namespace BHMS_Backend.Application.Users;

public sealed class SetUserAccountStatusCommandValidator
    : AbstractValidator<SetUserAccountStatusCommand>
{
    public SetUserAccountStatusCommandValidator()
    {
        RuleFor(command => command.Reason)
            .AccountText(UserAccountFields.Reason, BusinessReasonRules.MaxLength);
    }
}
